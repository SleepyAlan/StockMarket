using Microsoft.Extensions.Caching.Memory;
using Moq;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Features.Stocks.SearchStocks;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.Caching;

namespace StockMarket.Infrastructure.Tests.Caching;

public sealed class CachedStockSearchProviderTests : IDisposable
{
    private readonly Mock<IStockSearchProvider> _innerMock = new();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly CachedStockSearchProvider _sut;

    private static readonly IReadOnlyList<StockSearchResult> AppleResults =
        [new(new TickerSymbol("AAPL"), "APPLE INC", Exchange: null, Currency: null, SecurityType: "Common Stock")];

    public CachedStockSearchProviderTests()
    {
        _sut = new CachedStockSearchProvider(_innerMock.Object, _cache);
    }

    public void Dispose() => _cache.Dispose();

    #region SearchStocksAsync

    [Fact]
    public async Task SearchStocksAsync_WhenSameTermIsSearchedTwice_CallsProviderOnce()
    {
        // Arrange
        _innerMock
            .Setup(x => x.SearchStocksAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AppleResults);

        // Act
        var first = await _sut.SearchStocksAsync("apple");
        var second = await _sut.SearchStocksAsync("apple");

        // Assert
        Assert.Same(first, second);
        _innerMock.Verify(
            x => x.SearchStocksAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SearchStocksAsync_TreatsCaseAndSurroundingWhitespaceAsTheSameTerm()
    {
        // Arrange
        _innerMock
            .Setup(x => x.SearchStocksAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AppleResults);

        // Act
        await _sut.SearchStocksAsync("apple");
        await _sut.SearchStocksAsync("  APPLE ");

        // Assert
        _innerMock.Verify(
            x => x.SearchStocksAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SearchStocksAsync_WhenProviderFails_DoesNotCacheTheFailure()
    {
        // Arrange
        _innerMock
            .SetupSequence(x => x.SearchStocksAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MarketDataUnavailableException(
                "Finnhub", MarketDataFailureReason.RateLimited, "Finnhub returned 429."))
            .ReturnsAsync(AppleResults);

        // Act
        await Assert.ThrowsAsync<MarketDataUnavailableException>(() => _sut.SearchStocksAsync("apple"));
        var retry = await _sut.SearchStocksAsync("apple");

        // Assert
        Assert.Single(retry);
        _innerMock.Verify(
            x => x.SearchStocksAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    #endregion
}
