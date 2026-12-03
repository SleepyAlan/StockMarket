using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Features.Stocks.GetStockDetails;
using StockMarket.Application.Features.Stocks.SearchStocks;
using StockMarket.Domain.ValueObjects;
using StockMarket.Web.Controllers;
using StockMarket.Web.Models.Stocks;
using StockMarket.Web.Tests.Helpers;
using static StockMarket.Web.Tests.Builders.StockDetailsTestData;

namespace StockMarket.Web.Tests.Controller;

public sealed class StocksControllerTests
{
    // U+00B7 MIDDLE DOT, the separator in "AAPL · Nasdaq".
    private const string Dot = "\u00B7";

    private const string ProviderDownMessage =
        "Stock data is temporarily unavailable because the market-data provider isn't responding. Try again in a minute.";

    private readonly Mock<IStockSearchProvider> _searchProviderMock = new();
    private readonly Mock<IStockListingMetadataProvider> _listingProviderMock = new();
    private readonly Mock<ICompanyProfileProvider> _profileProviderMock = new();
    private readonly Mock<IQuoteProvider> _quoteProviderMock = new();
    private readonly ListLogger<StocksController> _logger = new();
    private readonly StocksController _sut;

    public StocksControllerTests()
    {
        // Nothing verifies unless a test says so with ListedOn, and nothing resolves unless it uses ArrangeListing.
        _listingProviderMock
            .Setup(x => x.FindBySymbolAsync(It.IsAny<TickerSymbol>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<VerifiedStockListing>());
        _listingProviderMock
            .Setup(x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VerifiedStockListing?)null);

        // The real handlers over mocked providers, so the controller is tested with what it actually calls.
        var searchHandler = new SearchStocksHandler(_searchProviderMock.Object, _listingProviderMock.Object);
        var detailsHandler = new GetStockDetailsHandler(
            _listingProviderMock.Object, _profileProviderMock.Object, _quoteProviderMock.Object);

        _sut = new StocksController(searchHandler, detailsHandler, _logger);
    }

    #region Search: landing and validation

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Index_WhenQueryIsBlank_ShowsLandingWithoutSearching(string? query)
    {
        // Act
        var result = await _sut.Index(new StockSearchInput { Query = query }, CancellationToken.None);

        // Assert
        var (view, model) = UnwrapSearch(result);
        model.Status.Should().Be(StockSearchStatus.Landing);
        view.StatusCode.Should().BeNull(); // 200
        VerifyNoSearch();
    }

    [Fact]
    public async Task Index_WhenModelStateIsInvalid_ShowsTheErrorWithoutSearching()
    {
        // Arrange: unit tests don't run validation attributes, so add the error the binder would have
        _sut.ModelState.AddModelError("q", "Keep searches to 100 characters or fewer.");

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "too long" }, CancellationToken.None);

        // Assert
        var (_, model) = UnwrapSearch(result);
        model.Status.Should().Be(StockSearchStatus.Invalid);
        model.Query.Should().Be("too long");
        model.QueryError.Should().Be("Keep searches to 100 characters or fewer.");
        VerifyNoSearch();
    }

    #endregion

    #region Search: results

    [Fact]
    public async Task Index_WhenHitIsVerified_ShowsItWithExchangeName()
    {
        // Arrange
        ProviderReturns("apple", Hit("AAPL", "APPLE INC"));
        ListedOn("AAPL", SupportedExchanges.Nasdaq);

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "apple" }, CancellationToken.None);

        // Assert
        var (view, model) = UnwrapSearch(result);
        view.StatusCode.Should().BeNull();
        model.Status.Should().Be(StockSearchStatus.Results);

        var item = model.Results.Should().ContainSingle().Subject;
        item.Symbol.Should().Be("AAPL");
        item.CompanyName.Should().Be("APPLE INC");
        item.Mic.Should().Be("XNAS");
        item.ExchangeName.Should().Be("Nasdaq");
        item.SecurityType.Should().Be("Common Stock");
    }

    [Fact]
    public async Task Index_WhenSomeHitsAreUnverified_HidesAndCountsThem()
    {
        // Arrange
        ProviderReturns("apple", Hit("AAPL", "APPLE INC"), Hit("AAPL.SW", "APPLE INC"));
        ListedOn("AAPL", SupportedExchanges.Nasdaq);

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "apple" }, CancellationToken.None);

        // Assert
        var (_, model) = UnwrapSearch(result);
        model.Results.Should().ContainSingle().Which.Symbol.Should().Be("AAPL");
        model.UnsupportedCount.Should().Be(1);
    }

    [Fact]
    public async Task Index_WhenNothingVerifies_ShowsNoResults()
    {
        // Arrange
        ProviderReturns("apple", Hit("AAPL.SW", "APPLE INC"));

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "apple" }, CancellationToken.None);

        // Assert
        var (view, model) = UnwrapSearch(result);
        view.StatusCode.Should().BeNull();
        model.Status.Should().Be(StockSearchStatus.NoResults);
        model.Results.Should().BeEmpty();
        model.UnsupportedCount.Should().Be(1);
    }

    [Fact]
    public async Task Index_SearchesTheTrimmedQuery()
    {
        // Arrange
        ProviderReturns("apple");

        // Act
        await _sut.Index(new StockSearchInput { Query = "  apple  " }, CancellationToken.None);

        // Assert
        _searchProviderMock.Verify(
            x => x.SearchStocksAsync("apple", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Index_PassesCancellationTokenToTheProvider()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        ProviderReturns("apple");

        // Act
        await _sut.Index(new StockSearchInput { Query = "apple" }, cts.Token);

        // Assert
        _searchProviderMock.Verify(x => x.SearchStocksAsync("apple", cts.Token), Times.Once);
    }

    #endregion

    #region Search: provider failures

    [Theory]
    [InlineData(MarketDataFailureReason.Unavailable)]
    [InlineData(MarketDataFailureReason.RateLimited)]
    [InlineData(MarketDataFailureReason.AccessDenied)]
    public async Task Index_WhenProviderFails_Returns503WithTheFormKept(MarketDataFailureReason reason)
    {
        // Arrange
        _searchProviderMock
            .Setup(x => x.SearchStocksAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MarketDataUnavailableException("Finnhub", reason, "Finnhub failed."));

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "apple" }, CancellationToken.None);

        // Assert
        var (view, model) = UnwrapSearch(result);
        view.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        model.Status.Should().Be(StockSearchStatus.Unavailable);
        model.Query.Should().Be("apple");
        model.UnavailableMessage.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Index_WhenVerificationFails_Returns503()
    {
        // Arrange: search works, but the symbol lists can't be loaded
        ProviderReturns("apple", Hit("AAPL", "APPLE INC"));
        _listingProviderMock
            .Setup(x => x.FindBySymbolAsync(It.IsAny<TickerSymbol>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MarketDataUnavailableException("Finnhub", MarketDataFailureReason.RateLimited, "429"));

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "apple" }, CancellationToken.None);

        // Assert
        var (view, model) = UnwrapSearch(result);
        view.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        model.UnavailableMessage.Should().StartWith("Search is busy");
    }

    #endregion

    #region Details: found

    [Fact]
    public async Task Details_WhenListingIsFound_ShowsTheDetailsPage()
    {
        // Arrange
        ArrangeApple();

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        var (view, model) = UnwrapDetails(result);
        view.StatusCode.Should().BeNull(); // 200
        model.Header.DisplayName.Should().Be("Apple Inc");
        model.QuoteStatus.Should().Be(MarketDataStatus.Loaded);
        model.About.ProfileStatus.Should().Be(MarketDataStatus.Loaded);
        _logger.Entries.Should().NotContain(e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Details_WhenRouteValuesAreLowercase_ResolvesTheUppercaseListing()
    {
        // Arrange
        ArrangeApple();

        // Act
        await _sut.Details("xnas", "aapl", CancellationToken.None);

        // Assert
        _listingProviderMock.Verify(
            x => x.ResolveAsync(Stock("AAPL", "XNAS"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Details_PassesTheVerifiedListingAndTokenToTheProviders()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var listing = ArrangeApple();

        // Act
        await _sut.Details("XNAS", "AAPL", cts.Token);

        // Assert
        _listingProviderMock.Verify(x => x.ResolveAsync(listing.Stock, cts.Token), Times.Once);
        _profileProviderMock.Verify(x => x.GetCompanyProfileAsync(listing.Stock, cts.Token), Times.Once);
        _quoteProviderMock.Verify(x => x.GetStockQuoteAsync(listing, cts.Token), Times.Once);
    }

    #endregion

    #region Details: not found

    [Theory]
    [InlineData("XNAS", "A!B")]
    [InlineData("XNAS", "ABCDEFGHIJKLMNOPQRSTU")]
    [InlineData("XN-S", "AAPL")]
    public async Task Details_WhenRouteCannotBeAListing_Returns404WithoutCallingProviders(string mic, string symbol)
    {
        // Act: without StockRoute these would throw inside the value-object constructors and become 500s
        var result = await _sut.Details(mic, symbol, CancellationToken.None);

        // Assert
        var (view, model) = UnwrapError(result);
        view.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        model.Kind.Should().Be(ListingErrorKind.NotFound);
        VerifyNothingResolved();
    }

    [Fact]
    public async Task Details_WhenSymbolIsNotListed_Returns404NamingTheListing()
    {
        // Act: ResolveAsync returns null unless a test arranges a listing
        var result = await _sut.Details("xnas", "zzzz", CancellationToken.None);

        // Assert
        var (view, model) = UnwrapError(result);
        view.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        model.Kind.Should().Be(ListingErrorKind.NotFound);
        model.Symbol.Should().Be("ZZZZ");
        model.ExchangeName.Should().Be("Nasdaq");
        model.Title.Should().Be("No listing for ZZZZ on Nasdaq");
        model.Message.Should().BeNull();
        _quoteProviderMock.Verify(
            x => x.GetStockQuoteAsync(It.IsAny<VerifiedStockListing>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Details_WhenExchangeIsUnsupported_Returns404WithoutVerifying()
    {
        // Act
        var result = await _sut.Details("xlon", "vod", CancellationToken.None);

        // Assert
        var (view, model) = UnwrapError(result);
        view.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        model.Title.Should().Be("No listing for VOD on XLON");
        VerifyNothingResolved();
    }

    #endregion

    #region Details: listing can't be verified

    [Theory]
    [InlineData(MarketDataFailureReason.Unavailable, ProviderDownMessage)]
    [InlineData(MarketDataFailureReason.RateLimited, "Stock data is busy right now. Wait a minute and try again.")]
    [InlineData(MarketDataFailureReason.AccessDenied, ProviderDownMessage)] // visitors can't fix a bad key
    public async Task Details_WhenListingCannotBeVerified_Returns503WithARetryMessage(
        MarketDataFailureReason reason, string expectedMessage)
    {
        // Arrange
        VerificationFails(reason);

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        var (view, model) = UnwrapError(result);
        view.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        model.Kind.Should().Be(ListingErrorKind.Unavailable);
        model.Title.Should().Be($"AAPL {Dot} Nasdaq");
        model.Message.Should().Be(expectedMessage);
    }

    [Theory]
    [InlineData(MarketDataFailureReason.Unavailable, LogLevel.Warning)]
    [InlineData(MarketDataFailureReason.RateLimited, LogLevel.Warning)]
    [InlineData(MarketDataFailureReason.AccessDenied, LogLevel.Error)] // a key or plan problem needs a person, not a retry
    public async Task Details_WhenListingCannotBeVerified_LogsByReason(MarketDataFailureReason reason, LogLevel expectedLevel)
    {
        // Arrange
        var failure = VerificationFails(reason);

        // Act
        await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        _logger.Entries.Should().ContainSingle(e => ReferenceEquals(e.Exception, failure))
            .Which.Level.Should().Be(expectedLevel);
    }

    #endregion

    #region Details: partial failures

    [Fact]
    public async Task Details_WhenQuoteFails_StillShowsTheRestOfThePage()
    {
        // Arrange
        ArrangeApple();
        QuoteFails(MarketDataFailureReason.Unavailable);

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        var (view, model) = UnwrapDetails(result);
        view.StatusCode.Should().BeNull();
        model.QuoteStatus.Should().Be(MarketDataStatus.Failed);
        model.Quote.Should().BeNull();
        model.Header.DisplayName.Should().Be("Apple Inc");
        model.About.ProfileStatus.Should().Be(MarketDataStatus.Loaded);
    }

    [Fact]
    public async Task Details_WhenProfileFails_StillShowsTheQuote()
    {
        // Arrange
        ArrangeApple();
        ProfileFails(MarketDataFailureReason.RateLimited);

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        var (view, model) = UnwrapDetails(result);
        view.StatusCode.Should().BeNull();
        model.About.ProfileStatus.Should().Be(MarketDataStatus.Failed);
        model.Quote.Should().NotBeNull();
        model.Header.DisplayName.Should().Be("APPLE INC"); // the catalogue's name
    }

    [Fact]
    public async Task Details_WhenProfileIsMissing_DoesNotLogAProblem()
    {
        // Arrange: no profile is normal for an ETF, so it isn't worth a warning
        var listing = Listing("SPY", "ARCX", name: "SPDR S&P 500 ETF TRUST");
        ArrangeListing(listing);
        _profileProviderMock
            .Setup(x => x.GetCompanyProfileAsync(listing.Stock, It.IsAny<CancellationToken>()))
            .ReturnsAsync((CompanyProfileResult?)null);
        _quoteProviderMock
            .Setup(x => x.GetStockQuoteAsync(listing, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Quote(612.40m, 614.25m, "SPY", "ARCX"));

        // Act
        var result = await _sut.Details("ARCX", "SPY", CancellationToken.None);

        // Assert
        var (_, model) = UnwrapDetails(result);
        model.About.ProfileStatus.Should().Be(MarketDataStatus.Missing);
        _logger.Entries.Should().NotContain(e => e.Level >= LogLevel.Warning);
    }

    [Theory]
    [InlineData(MarketDataFailureReason.Unavailable, LogLevel.Warning)]
    [InlineData(MarketDataFailureReason.RateLimited, LogLevel.Warning)]
    [InlineData(MarketDataFailureReason.AccessDenied, LogLevel.Error)]
    public async Task Details_WhenSectionsFail_LogsEachFailureByReason(MarketDataFailureReason reason, LogLevel expectedLevel)
    {
        // Arrange
        ArrangeApple();
        var profileFailure = ProfileFails(reason);
        var quoteFailure = QuoteFails(reason);

        // Act
        await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert: one entry per failed section, with its exception attached
        _logger.Entries.Should().ContainSingle(e => ReferenceEquals(e.Exception, profileFailure))
            .Which.Level.Should().Be(expectedLevel);
        _logger.Entries.Should().ContainSingle(e => ReferenceEquals(e.Exception, quoteFailure))
            .Which.Level.Should().Be(expectedLevel);
    }

    #endregion

    #region Helpers

    private static StockSearchResult Hit(string symbol, string companyName, string? securityType = "Common Stock") =>
        new(new TickerSymbol(symbol), companyName, Exchange: null, Currency: null, SecurityType: securityType);

    private void ProviderReturns(string searchTerm, params StockSearchResult[] hits) =>
        _searchProviderMock
            .Setup(x => x.SearchStocksAsync(searchTerm, It.IsAny<CancellationToken>()))
            .ReturnsAsync(hits);

    private void ListedOn(string symbol, ExchangeCode exchange) =>
        _listingProviderMock
            .Setup(x => x.FindBySymbolAsync(new TickerSymbol(symbol), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new VerifiedStockListing(
                    new StockReference(new TickerSymbol(symbol), exchange), new CurrencyCode("USD"), symbol, "Finnhub")
            });

    /// <summary>Apple on Nasdaq resolves, with a profile and a quote.</summary>
    private VerifiedStockListing ArrangeApple()
    {
        var listing = Listing();
        ArrangeListing(listing);
        _profileProviderMock
            .Setup(x => x.GetCompanyProfileAsync(listing.Stock, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Profile());
        _quoteProviderMock
            .Setup(x => x.GetStockQuoteAsync(listing, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Quote());
        return listing;
    }

    private void ArrangeListing(VerifiedStockListing listing) =>
        _listingProviderMock
            .Setup(x => x.ResolveAsync(listing.Stock, It.IsAny<CancellationToken>()))
            .ReturnsAsync(listing);

    private MarketDataUnavailableException VerificationFails(MarketDataFailureReason reason)
    {
        var failure = Failure(reason);
        _listingProviderMock
            .Setup(x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);
        return failure;
    }

    private MarketDataUnavailableException ProfileFails(MarketDataFailureReason reason)
    {
        var failure = Failure(reason);
        _profileProviderMock
            .Setup(x => x.GetCompanyProfileAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);
        return failure;
    }

    private MarketDataUnavailableException QuoteFails(MarketDataFailureReason reason)
    {
        var failure = Failure(reason);
        _quoteProviderMock
            .Setup(x => x.GetStockQuoteAsync(It.IsAny<VerifiedStockListing>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);
        return failure;
    }

    private static (ViewResult View, StockSearchViewModel Model) UnwrapSearch(IActionResult result)
    {
        var view = result.Should().BeOfType<ViewResult>().Subject;
        return (view, view.Model.Should().BeOfType<StockSearchViewModel>().Subject);
    }

    private static (ViewResult View, StockDetailsViewModel Model) UnwrapDetails(IActionResult result)
    {
        var view = result.Should().BeOfType<ViewResult>().Subject;
        return (view, view.Model.Should().BeOfType<StockDetailsViewModel>().Subject);
    }

    private static (ViewResult View, ListingErrorViewModel Model) UnwrapError(IActionResult result)
    {
        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.ViewName.Should().Be("ListingError");
        return (view, view.Model.Should().BeOfType<ListingErrorViewModel>().Subject);
    }

    private void VerifyNoSearch() =>
        _searchProviderMock.Verify(
            x => x.SearchStocksAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

    private void VerifyNothingResolved() =>
        _listingProviderMock.Verify(
            x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()), Times.Never);

    #endregion
}
