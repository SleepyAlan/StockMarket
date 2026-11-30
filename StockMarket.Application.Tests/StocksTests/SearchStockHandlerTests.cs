using FluentAssertions;
using Moq;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Features.Stocks.ResolveOrRegisterStockListing;
using StockMarket.Application.Features.Stocks.SearchStocks;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Tests.StocksTests;

public class SearchStockHandlerTests
{
    private static readonly CurrencyCode Usd = new("USD");

    private readonly Mock<IStockSearchProvider> _stockSearchProviderMock = new();
    private readonly Mock<IStockListingMetadataProvider> _listingMetadataProviderMock = new();
    private readonly SearchStocksHandler _sut;

    public SearchStockHandlerTests()
    {
        // Default: nothing verifies. Tests that need a verified listing set one up with ListedOn.
        _listingMetadataProviderMock
            .Setup(x => x.FindBySymbolAsync(It.IsAny<TickerSymbol>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<VerifiedStockListing>());

        _sut = new SearchStocksHandler(
            _stockSearchProviderMock.Object,
            _listingMetadataProviderMock.Object);
    }

    #region Input validation

    [Fact]
    public async Task HandleAsync_WhenQueryIsNull_ThrowsArgumentNullException()
    {
        // Act
        var action = () => _sut.HandleAsync(null!, CancellationToken.None);

        // Assert
        await action.Should().ThrowAsync<ArgumentNullException>()
            .WithParameterName("query");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    [InlineData("\n")]
    public async Task HandleAsync_WhenSearchTermIsNullOrWhitespace_ThrowsWithoutCallingProviders(string? searchTerm)
    {
        // Arrange
        var query = new SearchStocksQuery(searchTerm!);

        // Act
        var action = () => _sut.HandleAsync(query, CancellationToken.None);

        // Assert
        await action.Should().ThrowAsync<ArgumentException>();
        _stockSearchProviderMock.VerifyNoOtherCalls();
        _listingMetadataProviderMock.Verify(
            x => x.FindBySymbolAsync(It.IsAny<TickerSymbol>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task HandleAsync_WhenSearchTermIsAtMaximumLength_Succeeds()
    {
        // Arrange
        var searchTerm = new string('a', SearchStocksHandler.MaxSearchTermLength);
        ProviderReturns(searchTerm);

        // Act
        var action = () => _sut.HandleAsync(new SearchStocksQuery(searchTerm), CancellationToken.None);

        // Assert
        await action.Should().NotThrowAsync();
    }

    [Fact]
    public async Task HandleAsync_WhenSearchTermExceedsMaximumLength_ThrowsArgumentException()
    {
        // Arrange
        var searchTerm = new string('a', SearchStocksHandler.MaxSearchTermLength + 1);

        // Act
        var action = () => _sut.HandleAsync(new SearchStocksQuery(searchTerm), CancellationToken.None);

        // Assert
        await action.Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData("  AAPL", "AAPL")]
    [InlineData("AAPL  ", "AAPL")]
    [InlineData("  AAPL  ", "AAPL")]
    [InlineData("\tApple\t", "Apple")]
    [InlineData("   Microsoft   ", "Microsoft")]
    public async Task HandleAsync_WhenSearchTermHasLeadingOrTrailingWhitespace_SearchesTrimmedTerm(
        string searchTermWithWhitespace,
        string expectedTrimmedTerm)
    {
        // Arrange
        ProviderReturns(expectedTrimmedTerm, Hit("AAPL", "APPLE INC"));

        // Act
        var result = await _sut.HandleAsync(new SearchStocksQuery(searchTermWithWhitespace), CancellationToken.None);

        // Assert
        result.Should().HaveCount(1);
        _stockSearchProviderMock.Verify(
            x => x.SearchStocksAsync(expectedTrimmedTerm, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    #endregion

    #region Verification

    [Fact]
    public async Task HandleAsync_WhenProviderReturnsEmptyList_ReturnsEmptyList()
    {
        // Arrange
        ProviderReturns("NONEXISTENT");

        // Act
        var result = await _sut.HandleAsync(new SearchStocksQuery("NONEXISTENT"), CancellationToken.None);

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public async Task HandleAsync_WhenHitIsListedOnSupportedExchange_AttachesVerifiedExchangeAndCurrency()
    {
        // Arrange
        ProviderReturns("Apple", Hit("AAPL", "APPLE INC"));
        ListedOn("AAPL", SupportedExchanges.Nasdaq);

        // Act
        var result = await _sut.HandleAsync(new SearchStocksQuery("Apple"), CancellationToken.None);

        // Assert
        var stock = result.Should().ContainSingle().Subject;
        stock.Exchange.Should().Be(SupportedExchanges.Nasdaq);
        stock.Currency.Should().Be(Usd);
        stock.IsVerified.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_WhenHitIsNotListedOnAnySupportedExchange_LeavesItUnverified()
    {
        // Arrange
        ProviderReturns("Apple", Hit("AAPL.SW", "APPLE INC"));

        // Act
        var result = await _sut.HandleAsync(new SearchStocksQuery("Apple"), CancellationToken.None);

        // Assert
        var stock = result.Should().ContainSingle().Subject;
        stock.Exchange.Should().BeNull();
        stock.Currency.Should().BeNull();
        stock.IsVerified.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_WhenProviderClaimsAnExchangeThatIsNotVerified_ClearsIt()
    {
        // Arrange: a provider that guesses an exchange must not get that guess through
        var guessed = Hit("XYZ", "XYZ CORP") with
        {
            Exchange = SupportedExchanges.Nasdaq,
            Currency = Usd
        };
        ProviderReturns("XYZ", guessed);

        // Act
        var result = await _sut.HandleAsync(new SearchStocksQuery("XYZ"), CancellationToken.None);

        // Assert
        var stock = result.Should().ContainSingle().Subject;
        stock.Exchange.Should().BeNull();
        stock.Currency.Should().BeNull();
    }

    [Fact]
    public async Task HandleAsync_WhenSymbolIsListedOnTwoExchanges_ReturnsOneResultPerListing()
    {
        // Arrange: impossible in the US today, possible once other markets are supported
        ProviderReturns("Dual", Hit("DUAL", "DUAL LISTED CORP"));
        ListedOn("DUAL", SupportedExchanges.Nasdaq, SupportedExchanges.Nyse);

        // Act
        var result = await _sut.HandleAsync(new SearchStocksQuery("Dual"), CancellationToken.None);

        // Assert
        result.Select(r => r.Exchange).Should().Equal(SupportedExchanges.Nasdaq, SupportedExchanges.Nyse);
    }

    [Fact]
    public async Task HandleAsync_WhenProviderRepeatsASymbol_VerifiesAndReturnsItOnce()
    {
        // Arrange
        ProviderReturns("Apple", Hit("AAPL", "APPLE INC"), Hit("AAPL", "APPLE INC"));
        ListedOn("AAPL", SupportedExchanges.Nasdaq);

        // Act
        var result = await _sut.HandleAsync(new SearchStocksQuery("Apple"), CancellationToken.None);

        // Assert
        result.Should().ContainSingle();
        _listingMetadataProviderMock.Verify(
            x => x.FindBySymbolAsync(new TickerSymbol("AAPL"), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task HandleAsync_KeepsSecurityTypeThroughVerification()
    {
        // Arrange
        ProviderReturns("SPY", Hit("SPY", "SPDR S&P 500 ETF TRUST", securityType: "ETP"));
        ListedOn("SPY", SupportedExchanges.NyseArca);

        // Act
        var result = await _sut.HandleAsync(new SearchStocksQuery("SPY"), CancellationToken.None);

        // Assert
        result.Should().ContainSingle().Which.SecurityType.Should().Be("ETP");
    }

    #endregion

    #region Ordering

    [Fact]
    public async Task HandleAsync_PutsExactTickerMatchFirstAndOtherwiseKeepsProviderOrder()
    {
        // Arrange
        ProviderReturns("meta",
            Hit("METV", "ROUNDHILL BALL METAVERSE ETF", "ETP"),
            Hit("MTA", "METALLA ROYALTY & STREAMING"),
            Hit("META", "META PLATFORMS INC-CLASS A"),
            Hit("MEOH", "METHANEX CORP"));

        // Act
        var result = await _sut.HandleAsync(new SearchStocksQuery("meta"), CancellationToken.None);

        // Assert
        result.Select(r => r.Symbol.Value).Should().Equal("META", "METV", "MTA", "MEOH");
    }

    #endregion

    #region Failures and cancellation

    [Fact]
    public async Task HandleAsync_WhenCancellationTokenIsCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var cancellationToken = new CancellationToken(canceled: true);

        _stockSearchProviderMock
            .Setup(x => x.SearchStocksAsync("Apple", cancellationToken))
            .ThrowsAsync(new OperationCanceledException());

        // Act
        var action = () => _sut.HandleAsync(new SearchStocksQuery("Apple"), cancellationToken);

        // Assert
        await action.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData(typeof(HttpRequestException))]
    [InlineData(typeof(TimeoutException))]
    [InlineData(typeof(InvalidOperationException))]
    public async Task HandleAsync_WhenProviderThrowsException_PropagatesException(Type exceptionType)
    {
        // Arrange
        var exception = (Exception)Activator.CreateInstance(exceptionType)!;

        _stockSearchProviderMock
            .Setup(x => x.SearchStocksAsync("Apple", It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception);

        // Act
        var action = () => _sut.HandleAsync(new SearchStocksQuery("Apple"), CancellationToken.None);

        // Assert
        await action.Should().ThrowAsync<Exception>()
            .Where(ex => ex.GetType() == exceptionType);
    }

    [Fact]
    public async Task HandleAsync_WhenVerificationIsUnavailable_PropagatesMarketDataUnavailableException()
    {
        // Arrange
        ProviderReturns("Apple", Hit("AAPL", "APPLE INC"));

        _listingMetadataProviderMock
            .Setup(x => x.FindBySymbolAsync(It.IsAny<TickerSymbol>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MarketDataUnavailableException(
                "Finnhub", MarketDataFailureReason.RateLimited, "Finnhub returned 429."));

        // Act
        var action = () => _sut.HandleAsync(new SearchStocksQuery("Apple"), CancellationToken.None);

        // Assert
        (await action.Should().ThrowAsync<MarketDataUnavailableException>())
            .Which.Reason.Should().Be(MarketDataFailureReason.RateLimited);
    }

    [Fact]
    public async Task HandleAsync_PassesCancellationTokenToBothProviders()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var cancellationToken = cts.Token;

        ProviderReturns("Apple", Hit("AAPL", "APPLE INC"));

        // Act
        await _sut.HandleAsync(new SearchStocksQuery("Apple"), cancellationToken);

        // Assert
        _stockSearchProviderMock.Verify(
            x => x.SearchStocksAsync("Apple", cancellationToken), Times.Once);
        _listingMetadataProviderMock.Verify(
            x => x.FindBySymbolAsync(new TickerSymbol("AAPL"), cancellationToken), Times.Once);
    }

    #endregion

    #region Helpers

    private static StockSearchResult Hit(string symbol, string companyName, string? securityType = "Common Stock") =>
        new(new TickerSymbol(symbol), companyName, Exchange: null, Currency: null, SecurityType: securityType);

    private void ProviderReturns(string searchTerm, params StockSearchResult[] hits) =>
        _stockSearchProviderMock
            .Setup(x => x.SearchStocksAsync(searchTerm, It.IsAny<CancellationToken>()))
            .ReturnsAsync(hits);

    private void ListedOn(string symbol, params ExchangeCode[] exchanges) =>
        _listingMetadataProviderMock
            .Setup(x => x.FindBySymbolAsync(new TickerSymbol(symbol), It.IsAny<CancellationToken>()))
            .ReturnsAsync(exchanges
                .Select(exchange => new VerifiedStockListing(
                    new StockReference(new TickerSymbol(symbol), exchange), Usd, symbol, "Finnhub"))
                .ToList());

    #endregion
}
