using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Application.Features.Stocks.GetStockDetails;
using StockMarket.Application.Features.Stocks.SearchStocks;
using StockMarket.Application.Features.Watchlists.GetWatchlistMemberships;
using StockMarket.Domain.ValueObjects;
using StockMarket.Web.Controllers;
using StockMarket.Web.Models.Stocks;
using StockMarket.Web.Tests.Helpers;
using System.Security.Claims;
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
    private readonly Mock<IStockCatalogRepository> _catalogRepositoryMock = new();
    private readonly Mock<ICompanyProfileProvider> _profileProviderMock = new();
    private readonly Mock<IQuoteProvider> _quoteProviderMock = new();
    private readonly Mock<IWatchlistQueries> _watchlistQueriesMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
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

        // Nothing is stored unless a test uses ArrangeStoredApple, so a failed check is the 503 page.
        _catalogRepositoryMock
            .Setup(x => x.GetStoredListingAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VerifiedStockListing?)null);

        // The real handlers over mocked providers, so the controller is tested with what it actually calls.
        var searchHandler = new SearchStocksHandler(_searchProviderMock.Object, _listingProviderMock.Object);
        var detailsHandler = new GetStockDetailsHandler(
            _listingProviderMock.Object, _catalogRepositoryMock.Object,
            _profileProviderMock.Object, _quoteProviderMock.Object);
        var watchlistsHandler = new GetWatchlistMembershipsHandler(
            _watchlistQueriesMock.Object, _currentUserMock.Object);

        // No HttpContext, so nobody is signed in unless a test calls SignIn.
        _sut = new StocksController(searchHandler, detailsHandler, watchlistsHandler, _logger);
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

    // Nothing is stored in these tests, so there's no page to fall back to.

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

    #region Details: catalogue unavailable, listing stored

    [Fact]
    public async Task Details_WhenCatalogueFailsAndTheListingIsStored_ShowsTheDetailsPage()
    {
        // Arrange: someone added AAPL earlier, so the app stored it
        VerificationFails(MarketDataFailureReason.Unavailable);
        ArrangeStoredApple();

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert: the page instead of the 503, named from the stored company
        var (view, model) = UnwrapDetails(result);
        view.StatusCode.Should().BeNull(); // 200
        model.Header.DisplayName.Should().Be("Apple Inc");
    }

    [Theory]
    [InlineData(MarketDataFailureReason.Unavailable, LogLevel.Warning)]
    [InlineData(MarketDataFailureReason.RateLimited, LogLevel.Warning)]
    [InlineData(MarketDataFailureReason.AccessDenied, LogLevel.Error)]
    public async Task Details_WhenCatalogueFailsAndTheListingIsStored_LogsTheFailureOnceByReason(
        MarketDataFailureReason reason, LogLevel expectedLevel)
    {
        // Arrange
        var failure = VerificationFails(reason);
        ArrangeStoredApple();

        // Act
        await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert: the handler swallowed the failure, so this entry is the only trace of the outage
        var entry = _logger.Entries.Should().ContainSingle(e => ReferenceEquals(e.Exception, failure)).Which;
        entry.Level.Should().Be(expectedLevel);
        entry.Message.Should().StartWith("Verify listing ");
    }

    [Fact]
    public async Task Details_WhenSignedInAndCatalogueFailsButTheListingIsStored_ShowsTheWatchlists()
    {
        // Arrange
        VerificationFails(MarketDataFailureReason.Unavailable);
        ArrangeStoredApple();
        var userId = SignIn();
        HasWatchlists(userId, new WatchlistMembership(Guid.NewGuid(), "Tech", ContainsStock: true));

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        var (_, model) = UnwrapDetails(result);
        model.Header.Watchlists.Should().ContainSingle().Which.ContainsStock.Should().BeTrue();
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

    #region Details: watchlists

    [Fact]
    public async Task Details_WithoutAnHttpContext_HasNoWatchlistsAndDoesNotReadThem()
    {
        // Arrange: without an HttpContext, User is null, so the signed-in check has to be null-safe
        ArrangeApple();

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        var (_, model) = UnwrapDetails(result);
        model.Header.Watchlists.Should().BeNull();
        VerifyNoWatchlistRead();
    }

    [Fact]
    public async Task Details_WhenSignedOut_HasNoWatchlistsAndDoesNotReadThem()
    {
        // Arrange: a visitor as the app sees one, a principal whose identity isn't authenticated
        ArrangeApple();
        _sut.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
        };

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        var (_, model) = UnwrapDetails(result);
        model.Header.Watchlists.Should().BeNull();
        VerifyNoWatchlistRead();
    }

    [Fact]
    public async Task Details_WhenSignedIn_ReadsTheUsersWatchlistsForTheVerifiedStock()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        ArrangeApple();
        var userId = SignIn();

        // Act: lowercase route values, as a typed URL can have
        await _sut.Details("xnas", "aapl", cts.Token);

        // Assert: the verified listing's uppercase reference, and the action's token
        _watchlistQueriesMock.Verify(
            x => x.GetMembershipsAsync(userId, Stock("AAPL", "XNAS"), cts.Token), Times.Once);
    }

    [Fact]
    public async Task Details_WhenSignedIn_ShowsTheWatchlistsInTheQuerysOrder()
    {
        // Arrange: not A to Z, so any sorting on the way would show
        ArrangeApple();
        var userId = SignIn();
        var tech = new WatchlistMembership(Guid.NewGuid(), "Tech", ContainsStock: true);
        var dividends = new WatchlistMembership(Guid.NewGuid(), "Dividend picks", ContainsStock: false);
        HasWatchlists(userId, tech, dividends);

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        var (_, model) = UnwrapDetails(result);
        model.Header.Watchlists.Should().NotBeNull();
        model.Header.Watchlists!.Select(w => (w.Id, w.Name, w.ContainsStock)).Should().Equal(
            (tech.Id, "Tech", true),
            (dividends.Id, "Dividend picks", false));
    }

    [Fact]
    public async Task Details_WhenSignedInWithNoWatchlists_HasAnEmptyList()
    {
        // Arrange: SignIn gives the user no watchlists
        ArrangeApple();
        SignIn();

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert: empty, not null, so the page offers to create one rather than to log in
        var (_, model) = UnwrapDetails(result);
        model.Header.Watchlists.Should().NotBeNull().And.BeEmpty();
    }

    [Theory]
    [InlineData("XNAS", "A!B")] // can't be parsed
    [InlineData("XNAS", "ZZZZ")] // not listed
    [InlineData("XLON", "VOD")] // exchange not supported
    public async Task Details_WhenSignedInWithoutAListing_Returns404WithoutReadingWatchlists(string mic, string symbol)
    {
        // Arrange
        SignIn();

        // Act
        var result = await _sut.Details(mic, symbol, CancellationToken.None);

        // Assert
        var (view, _) = UnwrapError(result);
        view.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        VerifyNoWatchlistRead();
    }

    [Fact]
    public async Task Details_WhenSignedInAndListingCannotBeVerified_Returns503WithoutReadingWatchlists()
    {
        // Arrange
        SignIn();
        VerificationFails(MarketDataFailureReason.Unavailable);

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        var (view, _) = UnwrapError(result);
        view.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        VerifyNoWatchlistRead();
    }

    [Fact]
    public async Task Details_WhenSignedInAndQuoteAndProfileFail_StillShowsTheWatchlists()
    {
        // Arrange: the page still renders, so its watchlist menu should too
        ArrangeApple();
        QuoteFails(MarketDataFailureReason.Unavailable);
        ProfileFails(MarketDataFailureReason.RateLimited);
        var userId = SignIn();
        HasWatchlists(userId, new WatchlistMembership(Guid.NewGuid(), "Tech", ContainsStock: false));

        // Act
        var result = await _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        var (view, model) = UnwrapDetails(result);
        view.StatusCode.Should().BeNull();
        model.Header.Watchlists.Should().ContainSingle().Which.Name.Should().Be("Tech");
    }

    [Fact]
    public async Task Details_WhenReadingWatchlistsFails_LetsTheExceptionThrough()
    {
        // Arrange: a database failure is a 500, not a page with an empty menu
        ArrangeApple();
        var userId = SignIn();
        _watchlistQueriesMock
            .Setup(x => x.GetMembershipsAsync(userId, It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The database is down."));

        // Act
        var act = () => _sut.Details("XNAS", "AAPL", CancellationToken.None);

        // Assert
        await act.Should().ThrowExactlyAsync<InvalidOperationException>();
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

    /// <summary>Apple on Nasdaq as the app stored it when someone first added it.</summary>
    private void ArrangeStoredApple()
    {
        var stored = StoredListing();
        _catalogRepositoryMock
            .Setup(x => x.GetStoredListingAsync(stored.Stock, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
    }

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

    /// <summary>
    /// Signs a user in the way a real request carries one: an authenticated principal on the HttpContext, for the
    /// controller's check, and the same id from ICurrentUserService, for the handler. The user has no watchlists until
    /// a test gives them some.
    /// </summary>
    private Guid SignIn()
    {
        var userId = Guid.NewGuid();
        _currentUserMock.Setup(x => x.UserId).Returns(userId);
        var identity = new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()) }, authenticationType: "Test");
        _sut.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
        HasWatchlists(userId);
        return userId;
    }

    private void HasWatchlists(Guid userId, params WatchlistMembership[] watchlists) =>
        _watchlistQueriesMock
            .Setup(x => x.GetMembershipsAsync(userId, It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(watchlists);

    private void VerifyNoWatchlistRead() =>
        _watchlistQueriesMock.Verify(
            x => x.GetMembershipsAsync(It.IsAny<Guid>(), It.IsAny<StockReference>(), It.IsAny<CancellationToken>()),
            Times.Never);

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
