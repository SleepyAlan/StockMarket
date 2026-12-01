using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Web;
using Microsoft.Extensions.Caching.Memory;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.StockMarketData.Finnhub;
using StockMarket.Infrastructure.StockMarketData.Finnhub.Providers;
using StockMarket.Infrastructure.Tests.Helpers;

namespace StockMarket.Infrastructure.Tests.StockMarketData.Finnhub;

public sealed class FinnhubStockListingMetadataProviderTests : IDisposable
{
    // One symbol list per MIC, served by the stub according to the mic= query parameter.
    // Exchanges not listed here get an empty list.
    private static readonly Dictionary<string, string> Catalogs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["XNAS"] = """
            [
              { "symbol": "AAPL",  "displaySymbol": "AAPL",   "mic": "XNAS", "currency": "USD", "description": "APPLE INC" },
              { "symbol": "DUPE",  "displaySymbol": "DUPE",   "mic": "XNAS", "currency": "USD", "description": "FIRST" },
              { "symbol": "DUPE",  "displaySymbol": "DUPE",   "mic": "XNAS", "currency": "USD", "description": "SECOND" },
              { "symbol": "NOCCY", "displaySymbol": "NOCCY",  "mic": "XNAS", "currency": null,  "description": "NO CURRENCY" },
              { "symbol": "MAPD",  "displaySymbol": "MAPD.X", "mic": "XNAS", "currency": "USD", "description": "NEEDS MAPPING" },
              { "symbol": "OTHER", "displaySymbol": "OTHER",  "mic": "XNYS", "currency": "USD", "description": "DIFFERENT EXCHANGE" }
            ]
            """,
        ["ARCX"] = """
            [
              { "symbol": "SPY", "displaySymbol": "SPY", "mic": "ARCX", "currency": "USD", "description": "SPDR S&P 500 ETF TRUST" }
            ]
            """
    };

    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly ConcurrentQueue<string> _requestedMics = new();

    public void Dispose() => _cache.Dispose();

    private FinnhubStockListingMetadataProvider CreateSut(
        Func<HttpRequestMessage, HttpResponseMessage>? respond = null)
    {
        respond ??= request =>
        {
            Assert.Equal("/api/v1/stock/symbol", request.RequestUri!.AbsolutePath);

            var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
            Assert.Equal("US", query["exchange"]);

            string mic = query["mic"] ?? string.Empty;
            _requestedMics.Enqueue(mic);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    Catalogs.GetValueOrDefault(mic, "[]"), Encoding.UTF8, "application/json")
            };
        };

        var httpClient = new HttpClient(new StubHttpMessageHandler(respond))
        {
            BaseAddress = new Uri("https://finnhub.io/api/v1/")
        };

        return new FinnhubStockListingMetadataProvider(
            new FinnhubSymbolCatalog(new FinnhubClient(httpClient), _cache));
    }

    private static StockReference Stock(string symbol, string mic) =>
        new(new TickerSymbol(symbol), new ExchangeCode(mic));

    #region ResolveAsync

    [Fact]
    public async Task ResolveAsync_CarriesTheCatalogueName()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var listing = await sut.ResolveAsync(Stock("SPY", "ARCX"));

        // Assert
        Assert.NotNull(listing);
        Assert.Equal("SPDR S&P 500 ETF TRUST", listing.Name);
    }

    [Fact]
    public async Task ResolveAsync_WhenListedOnThatExchange_ReturnsVerifiedListing()
    {
        // Arrange
        var sut = CreateSut();
        var stock = Stock("AAPL", "XNAS");

        // Act
        var listing = await sut.ResolveAsync(stock);

        // Assert
        Assert.NotNull(listing);
        Assert.Equal(stock, listing.Stock);
        Assert.Equal(new CurrencyCode("USD"), listing.Currency);
        Assert.Equal("AAPL", listing.ProviderSymbol);
        Assert.Equal(FinnhubClient.ProviderName, listing.Provider);
    }

    [Fact]
    public async Task ResolveAsync_WhenListedOnADifferentExchange_ReturnsNull()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var listing = await sut.ResolveAsync(Stock("AAPL", "XNYS"));

        // Assert
        Assert.Null(listing);
    }

    [Fact]
    public async Task ResolveAsync_WhenExchangeIsNotSupported_ThrowsWithoutCallingFinnhub()
    {
        // Arrange
        var sut = CreateSut();

        // Act & Assert
        await Assert.ThrowsAsync<NotSupportedException>(() => sut.ResolveAsync(Stock("RY", "XTSE")));
        Assert.Empty(_requestedMics);
    }

    [Theory]
    [InlineData("DUPE")]   // listed twice on one exchange: ambiguous
    [InlineData("NOCCY")]  // no currency
    [InlineData("MAPD")]   // display symbol differs from trading symbol
    [InlineData("OTHER")]  // entry's MIC isn't the exchange that was asked for
    public async Task ResolveAsync_WhenEntryCannotBeVerifiedWithoutGuessing_ReturnsNull(string symbol)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var listing = await sut.ResolveAsync(Stock(symbol, "XNAS"));

        // Assert
        Assert.Null(listing);
    }

    #endregion

    #region FindBySymbolAsync

    [Fact]
    public async Task FindBySymbolAsync_WhenListedOnOneSupportedExchange_ReturnsThatListing()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var listings = await sut.FindBySymbolAsync(new TickerSymbol("SPY"));

        // Assert
        var listing = Assert.Single(listings);
        Assert.Equal(SupportedExchanges.NyseArca, listing.Stock.Exchange);
        Assert.Equal(new CurrencyCode("USD"), listing.Currency);
    }

    [Fact]
    public async Task FindBySymbolAsync_WhenListedNowhere_ReturnsEmpty()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var listings = await sut.FindBySymbolAsync(new TickerSymbol("ZZZZ"));

        // Assert
        Assert.Empty(listings);
    }

    [Fact]
    public async Task FindBySymbolAsync_LoadsEachExchangeListOnceThenServesFromCache()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        await sut.FindBySymbolAsync(new TickerSymbol("SPY"));
        await sut.FindBySymbolAsync(new TickerSymbol("AAPL"));
        await sut.ResolveAsync(Stock("AAPL", "XNAS"));

        // Assert: one request per supported exchange, none repeated
        Assert.Equal(
            SupportedExchanges.All.Select(e => e.Value).Order().ToArray(),
            _requestedMics.Order().ToArray());
    }

    [Fact]
    public async Task FindBySymbolAsync_WhenFinnhubIsRateLimited_ThrowsMarketDataUnavailable()
    {
        // Arrange
        var sut = CreateSut(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => sut.FindBySymbolAsync(new TickerSymbol("AAPL")));

        // Assert
        Assert.Equal(MarketDataFailureReason.RateLimited, ex.Reason);
    }

    #endregion
}