using FluentAssertions;
using Moq;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Features.Stocks.GetStockDetails;
using StockMarket.Domain.ValueObjects;
using Xunit;

namespace StockMarket.Application.Tests.StocksTests;

public class GetStockDetailsHandlerTests
{
    private static readonly StockReference Aapl = new(new TickerSymbol("AAPL"), SupportedExchanges.Nasdaq);

    private static readonly VerifiedStockListing AaplListing =
        new(Aapl, new CurrencyCode("USD"), "AAPL", "Finnhub", "APPLE INC");

    private readonly Mock<IStockListingMetadataProvider> _listingProviderMock = new();
    private readonly Mock<ICompanyProfileProvider> _profileProviderMock = new();
    private readonly Mock<IQuoteProvider> _quoteProviderMock = new();
    private readonly GetStockDetailsHandler _handler;

    public GetStockDetailsHandlerTests()
    {
        _listingProviderMock
            .Setup(x => x.ResolveAsync(Aapl, It.IsAny<CancellationToken>()))
            .ReturnsAsync(AaplListing);

        _handler = new GetStockDetailsHandler(
            _listingProviderMock.Object, _profileProviderMock.Object, _quoteProviderMock.Object);
    }

    #region Helpers

    private static CompanyProfileResult Profile() =>
        new(Aapl, "Apple Inc", "US", "Technology", null, null, "https://www.apple.com/");

    private static StockQuote Quote() =>
        new(Aapl,
            new Money(278.85m, new CurrencyCode("USD")),
            new Money(275.73m, new CurrencyCode("USD")),
            DateTimeOffset.UtcNow,
            "Finnhub",
            MarketDataDelay.Unknown);

    private static MarketDataUnavailableException Unavailable(MarketDataFailureReason reason = MarketDataFailureReason.Unavailable) =>
        new("Finnhub", reason, "Finnhub failed.");

    private void ProfileReturns(CompanyProfileResult? profile) =>
        _profileProviderMock
            .Setup(x => x.GetCompanyProfileAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(profile);

    private void QuoteReturns(StockQuote? quote) =>
        _quoteProviderMock
            .Setup(x => x.GetStockQuoteAsync(It.IsAny<VerifiedStockListing>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(quote);

    private void VerifyNoMarketDataCalls()
    {
        _profileProviderMock.Verify(
            x => x.GetCompanyProfileAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()), Times.Never);
        _quoteProviderMock.Verify(
            x => x.GetStockQuoteAsync(It.IsAny<VerifiedStockListing>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region Validation

    [Fact]
    public async Task HandleAsync_WithNullQuery_ThrowsArgumentNullException()
    {
        var exception = await Assert.ThrowsAsync<ArgumentNullException>(
            () => _handler.HandleAsync(null!, CancellationToken.None));

        exception.ParamName.Should().Be("query");
    }

    [Fact]
    public async Task HandleAsync_WithNullStock_ThrowsArgumentNullException()
    {
        var exception = await Assert.ThrowsAsync<ArgumentNullException>(
            () => _handler.HandleAsync(new GetStockDetailsQuery(Stock: null!), CancellationToken.None));

        exception.ParamName.Should().Be("Stock");
    }

    #endregion

    #region Listing verification

    [Fact]
    public async Task HandleAsync_WhenExchangeIsNotSupported_ReturnsNullWithoutCallingProviders()
    {
        // Arrange
        var toronto = new StockReference(new TickerSymbol("RY"), new ExchangeCode("XTSE"));

        // Act
        var result = await _handler.HandleAsync(new GetStockDetailsQuery(toronto));

        // Assert
        result.Should().BeNull();
        _listingProviderMock.Verify(
            x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyNoMarketDataCalls();
    }

    [Fact]
    public async Task HandleAsync_WhenListingIsNotOnThatExchange_ReturnsNullWithoutLoadingData()
    {
        // Arrange: AAPL isn't listed on NYSE, so the catalogue returns nothing
        var wrongExchange = new StockReference(new TickerSymbol("AAPL"), SupportedExchanges.Nyse);

        // Act
        var result = await _handler.HandleAsync(new GetStockDetailsQuery(wrongExchange));

        // Assert
        result.Should().BeNull();
        VerifyNoMarketDataCalls();
    }

    [Fact]
    public async Task HandleAsync_WhenListingCannotBeVerified_Throws()
    {
        // Arrange: without a verified listing there's no page to show, so this one isn't softened
        _listingProviderMock
            .Setup(x => x.ResolveAsync(Aapl, It.IsAny<CancellationToken>()))
            .ThrowsAsync(Unavailable(MarketDataFailureReason.RateLimited));

        // Act & Assert
        var exception = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => _handler.HandleAsync(new GetStockDetailsQuery(Aapl)));

        exception.Reason.Should().Be(MarketDataFailureReason.RateLimited);
        VerifyNoMarketDataCalls();
    }

    #endregion

    #region Loaded, missing and failed sections

    [Fact]
    public async Task HandleAsync_WhenEverythingLoads_ReturnsListingProfileAndQuote()
    {
        // Arrange
        var profile = Profile();
        var quote = Quote();
        ProfileReturns(profile);
        QuoteReturns(quote);

        // Act
        var result = await _handler.HandleAsync(new GetStockDetailsQuery(Aapl));

        // Assert
        result.Should().NotBeNull();
        result!.Listing.Should().Be(AaplListing);
        result.Profile.Status.Should().Be(MarketDataStatus.Loaded);
        result.Profile.Value.Should().Be(profile);
        result.Quote.Status.Should().Be(MarketDataStatus.Loaded);
        result.Quote.Value.Should().Be(quote);
    }

    [Fact]
    public async Task HandleAsync_PassesTheVerifiedListingToTheQuoteProvider()
    {
        // Arrange: the listing carries the currency the quote provider needs
        QuoteReturns(Quote());

        // Act
        await _handler.HandleAsync(new GetStockDetailsQuery(Aapl));

        // Assert
        _quoteProviderMock.Verify(x => x.GetStockQuoteAsync(AaplListing, It.IsAny<CancellationToken>()), Times.Once);
        _profileProviderMock.Verify(x => x.GetCompanyProfileAsync(Aapl, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleAsync_WhenThereIsNoProfile_MarksItMissingAndKeepsTheQuote()
    {
        // Arrange: Finnhub has no profile for most ETFs
        ProfileReturns(null);
        QuoteReturns(Quote());

        // Act
        var result = await _handler.HandleAsync(new GetStockDetailsQuery(Aapl));

        // Assert
        result!.Profile.Status.Should().Be(MarketDataStatus.Missing);
        result.Profile.Value.Should().BeNull();
        result.Quote.IsLoaded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_WhenTheProfileProviderFails_MarksItFailedAndKeepsTheQuote()
    {
        // Arrange
        var failure = Unavailable();
        _profileProviderMock
            .Setup(x => x.GetCompanyProfileAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);
        QuoteReturns(Quote());

        // Act
        var result = await _handler.HandleAsync(new GetStockDetailsQuery(Aapl));

        // Assert
        result!.Profile.Status.Should().Be(MarketDataStatus.Failed);
        result.Profile.Error.Should().BeSameAs(failure);
        result.Quote.IsLoaded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_WhenTheQuoteProviderFails_MarksItFailedAndKeepsTheProfile()
    {
        // Arrange
        ProfileReturns(Profile());
        _quoteProviderMock
            .Setup(x => x.GetStockQuoteAsync(It.IsAny<VerifiedStockListing>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(Unavailable(MarketDataFailureReason.RateLimited));

        // Act
        var result = await _handler.HandleAsync(new GetStockDetailsQuery(Aapl));

        // Assert
        result!.Quote.Status.Should().Be(MarketDataStatus.Failed);
        result.Quote.Error!.Reason.Should().Be(MarketDataFailureReason.RateLimited);
        result.Profile.IsLoaded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_WhenBothProvidersFail_StillReturnsTheListing()
    {
        // Arrange
        _profileProviderMock
            .Setup(x => x.GetCompanyProfileAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(Unavailable());
        _quoteProviderMock
            .Setup(x => x.GetStockQuoteAsync(It.IsAny<VerifiedStockListing>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(Unavailable());

        // Act
        var result = await _handler.HandleAsync(new GetStockDetailsQuery(Aapl));

        // Assert
        result.Should().NotBeNull();
        result!.Listing.Should().Be(AaplListing);
        result.Profile.Status.Should().Be(MarketDataStatus.Failed);
        result.Quote.Status.Should().Be(MarketDataStatus.Failed);
    }

    [Fact]
    public async Task HandleAsync_WhenAProviderThrowsSomethingElse_Propagates()
    {
        // Arrange: only provider outages are softened; a bug should still surface
        ProfileReturns(Profile());
        _quoteProviderMock
            .Setup(x => x.GetStockQuoteAsync(It.IsAny<VerifiedStockListing>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("bug"));

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => _handler.HandleAsync(new GetStockDetailsQuery(Aapl)));
    }

    #endregion

    #region Cancellation

    [Fact]
    public async Task HandleAsync_PassesTheCancellationTokenToEveryProvider()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        _listingProviderMock.Setup(x => x.ResolveAsync(Aapl, cts.Token)).ReturnsAsync(AaplListing);
        ProfileReturns(Profile());
        QuoteReturns(Quote());

        // Act
        await _handler.HandleAsync(new GetStockDetailsQuery(Aapl), cts.Token);

        // Assert
        _listingProviderMock.Verify(x => x.ResolveAsync(Aapl, cts.Token), Times.Once);
        _profileProviderMock.Verify(x => x.GetCompanyProfileAsync(Aapl, cts.Token), Times.Once);
        _quoteProviderMock.Verify(x => x.GetStockQuoteAsync(AaplListing, cts.Token), Times.Once);
    }

    [Fact]
    public async Task HandleAsync_WhenCancelled_ThrowsInsteadOfReturningAFailedSection()
    {
        // Arrange
        ProfileReturns(Profile());
        _quoteProviderMock
            .Setup(x => x.GetStockQuoteAsync(It.IsAny<VerifiedStockListing>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());

        // Act & Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _handler.HandleAsync(new GetStockDetailsQuery(Aapl)));
    }

    #endregion
}