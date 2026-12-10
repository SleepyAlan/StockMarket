using Microsoft.Extensions.Logging;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.StockMarketData.Finnhub;
using StockMarket.Infrastructure.Tests.Helpers;

namespace StockMarket.Infrastructure.Tests.StockMarketData.Finnhub;

/// <summary>
/// The catalogue's download rules (5E1): fresh lists answer from memory, overlapping callers share one download,
/// refusals are remembered for a while, and a failed refresh falls back to the previous list. Which entries count
/// as verified listings is covered by <see cref="FinnhubStockListingMetadataProviderTests"/>.
/// </summary>
public sealed class FinnhubSymbolCatalogTests
{
    private const string NasdaqList = """
        [{ "symbol": "AAPL", "displaySymbol": "AAPL", "mic": "XNAS", "currency": "USD" }]
        """;

    // The Nasdaq list after a refresh: MSFT has been added.
    private const string RefreshedNasdaqList = """
        [
          { "symbol": "AAPL", "displaySymbol": "AAPL", "mic": "XNAS", "currency": "USD" },
          { "symbol": "MSFT", "displaySymbol": "MSFT", "mic": "XNAS", "currency": "USD" }
        ]
        """;

    private const string ArcaList = """
        [{ "symbol": "SPY", "displaySymbol": "SPY", "mic": "ARCX", "currency": "USD" }]
        """;

    private static readonly ExchangeCode Nasdaq = SupportedExchanges.Nasdaq;
    private static readonly TickerSymbol Apple = new("AAPL");
    private static readonly TickerSymbol Msft = new("MSFT");
    private static readonly TickerSymbol Spy = new("SPY");

    private readonly FakeSymbolListHandler _finnhub = new();
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 10, 19, 0, 0, TimeSpan.Zero));
    private readonly RecordingLogger<FinnhubSymbolCatalog> _logger = new();
    private readonly FinnhubSymbolCatalog _sut;

    public FinnhubSymbolCatalogTests()
    {
        _finnhub.SetList("XNAS", NasdaqList);
        _finnhub.SetList("ARCX", ArcaList);

        _sut = new FinnhubSymbolCatalog(FinnhubTestServices.ScopesWithFinnhubClient(_finnhub), _clock, _logger);
    }

    #region FindAsync: fresh and expired lists

    [Fact]
    public async Task FindAsync_WhenTheListIsYoungerThanItsLifetime_AnswersFromMemory()
    {
        // Arrange
        await _sut.FindAsync(Nasdaq, Apple);
        _clock.Advance(FinnhubSymbolCatalog.ListLifetime - TimeSpan.FromSeconds(1));

        // Act
        var listing = await _sut.FindAsync(Nasdaq, Apple);

        // Assert
        Assert.NotNull(listing);
        Assert.Equal(1, _finnhub.RequestCount);
    }

    [Fact]
    public async Task FindAsync_WhenTheListHasReachedItsLifetime_DownloadsItAgain()
    {
        // Arrange
        await _sut.FindAsync(Nasdaq, Apple);
        _finnhub.SetList("XNAS", RefreshedNasdaqList);
        _clock.Advance(FinnhubSymbolCatalog.ListLifetime);

        // Act: MSFT is only in the new list
        var listing = await _sut.FindAsync(Nasdaq, Msft);

        // Assert
        Assert.NotNull(listing);
        Assert.Equal(2, _finnhub.RequestCount);
    }

    #endregion

    #region FindAsync: overlapping callers

    [Fact]
    public async Task FindAsync_WhenCallsOverlap_SharesOneDownload()
    {
        // Arrange
        _finnhub.Hold();

        // Act
        var calls = Enumerable.Range(0, 3).Select(_ => _sut.FindAsync(Nasdaq, Apple)).ToArray();
        await _finnhub.WaitForRequestsAsync(1);
        await Task.Delay(100); // time for a second download to start, if the calls weren't sharing one
        int requestsWhileHeld = _finnhub.RequestCount;
        _finnhub.Release();
        var listings = await Task.WhenAll(calls);

        // Assert
        Assert.Equal(1, requestsWhileHeld);
        Assert.All(listings, listing => Assert.NotNull(listing));
    }

    [Fact]
    public async Task FindAsync_WhenTheCallerCancels_StopsWaitingForTheDownload()
    {
        // Arrange
        _finnhub.Hold();
        using var cancellation = new CancellationTokenSource();
        var call = _sut.FindAsync(Nasdaq, Apple, cancellation.Token);
        await _finnhub.WaitForRequestsAsync(1);

        // Act
        cancellation.Cancel();

        // Assert: gives up while the download is still held
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        _finnhub.Release();
    }

    [Fact]
    public async Task FindAsync_WhenOneWaitingCallerCancels_OthersStillGetTheList()
    {
        // Arrange: the caller that cancels is the one that started the download
        _finnhub.Hold();
        using var cancellation = new CancellationTokenSource();
        var cancelledCall = _sut.FindAsync(Nasdaq, Apple, cancellation.Token);
        var otherCall = _sut.FindAsync(Nasdaq, Apple);
        await _finnhub.WaitForRequestsAsync(1);

        // Act
        cancellation.Cancel();
        _finnhub.Release();
        await Record.ExceptionAsync(() => cancelledCall);
        var listing = await otherCall;

        // Assert
        Assert.NotNull(listing);
        Assert.Equal(1, _finnhub.RequestCount);
    }

    #endregion

    #region FindAsync: refused and failed downloads

    [Fact]
    public async Task FindAsync_AfterARefusedDownload_FailsWithoutCallingFinnhubUntilTheWindowEnds()
    {
        // Arrange
        _finnhub.RefuseNext("XNAS");
        await Assert.ThrowsAsync<MarketDataUnavailableException>(() => _sut.FindAsync(Nasdaq, Apple));
        _clock.Advance(FinnhubSymbolCatalog.FailureWindow - TimeSpan.FromSeconds(1));

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(() => _sut.FindAsync(Nasdaq, Apple));

        // Assert
        Assert.Equal(MarketDataFailureReason.RateLimited, ex.Reason);
        Assert.Equal(FinnhubClient.ProviderName, ex.Provider);
        Assert.Equal(1, _finnhub.RequestCount);
    }

    [Fact]
    public async Task FindAsync_DuringTheFailureWindow_ReportsTheTimeRemaining()
    {
        // Arrange
        _finnhub.RefuseNext("XNAS");
        await Assert.ThrowsAsync<MarketDataUnavailableException>(() => _sut.FindAsync(Nasdaq, Apple));
        _clock.Advance(TimeSpan.FromSeconds(20));

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(() => _sut.FindAsync(Nasdaq, Apple));

        // Assert
        Assert.Equal<TimeSpan?>(FinnhubSymbolCatalog.FailureWindow - TimeSpan.FromSeconds(20), ex.RetryAfter);
    }

    [Fact]
    public async Task FindAsync_DuringTheFailureWindow_ThrowsANewExceptionEachTime()
    {
        // Arrange
        _finnhub.RefuseNext("XNAS");
        var original = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => _sut.FindAsync(Nasdaq, Apple));

        // Act
        var first = await Assert.ThrowsAsync<MarketDataUnavailableException>(() => _sut.FindAsync(Nasdaq, Apple));
        var second = await Assert.ThrowsAsync<MarketDataUnavailableException>(() => _sut.FindAsync(Nasdaq, Apple));

        // Assert: one shared instance would have its stack trace rewritten by every request that throws it
        Assert.NotSame(original, first);
        Assert.NotSame(first, second);
    }

    [Fact]
    public async Task FindAsync_WhenTheFailureWindowHasPassed_DownloadsAgain()
    {
        // Arrange
        _finnhub.RefuseNext("XNAS");
        await Assert.ThrowsAsync<MarketDataUnavailableException>(() => _sut.FindAsync(Nasdaq, Apple));
        _clock.Advance(FinnhubSymbolCatalog.FailureWindow);

        // Act
        var listing = await _sut.FindAsync(Nasdaq, Apple);

        // Assert
        Assert.NotNull(listing);
        Assert.Equal(2, _finnhub.RequestCount);
    }

    [Fact]
    public async Task FindAsync_WhenFinnhubSendsRetryAfter_WaitsThatLongInstead()
    {
        // Arrange: Finnhub asks for longer than the default window
        var retryAfter = FinnhubSymbolCatalog.FailureWindow * 5;
        _finnhub.RefuseNext("XNAS", retryAfter: retryAfter);
        await Assert.ThrowsAsync<MarketDataUnavailableException>(() => _sut.FindAsync(Nasdaq, Apple));
        _clock.Advance(retryAfter - TimeSpan.FromSeconds(1));

        // Act
        await Assert.ThrowsAsync<MarketDataUnavailableException>(() => _sut.FindAsync(Nasdaq, Apple));

        // Assert
        Assert.Equal(1, _finnhub.RequestCount);
    }

    [Fact]
    public async Task FindAsync_AfterARefusedDownload_StillDownloadsOtherExchanges()
    {
        // Arrange
        _finnhub.RefuseNext("XNAS");
        await Assert.ThrowsAsync<MarketDataUnavailableException>(() => _sut.FindAsync(Nasdaq, Apple));

        // Act
        var listing = await _sut.FindAsync(SupportedExchanges.NyseArca, Spy);

        // Assert
        Assert.NotNull(listing);
        Assert.Equal(new[] { "XNAS", "ARCX" }, _finnhub.RequestedMics.ToArray());
    }

    [Fact]
    public async Task FindAsync_WhenTheDownloadFailsUnexpectedly_TriesAgainOnTheNextCall()
    {
        // Arrange: a bug rather than a provider refusal, so there's nothing to remember
        _finnhub.ThrowNext("XNAS", new InvalidOperationException("Unexpected failure."));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.FindAsync(Nasdaq, Apple));

        // Act
        var listing = await _sut.FindAsync(Nasdaq, Apple);

        // Assert
        Assert.NotNull(listing);
        Assert.Equal(2, _finnhub.RequestCount);
    }

    #endregion

    #region FindAsync: refused refreshes

    [Fact]
    public async Task FindAsync_WhenARefreshIsRefused_AnswersFromThePreviousList()
    {
        // Arrange
        await _sut.FindAsync(Nasdaq, Apple);
        _clock.Advance(FinnhubSymbolCatalog.ListLifetime);
        _finnhub.RefuseNext("XNAS");

        // Act
        var listing = await _sut.FindAsync(Nasdaq, Apple);

        // Assert: the refresh was tried, and the old list answered
        Assert.NotNull(listing);
        Assert.Equal(2, _finnhub.RequestCount);
    }

    [Fact]
    public async Task FindAsync_WhenARefreshIsRefused_LogsAWarningNamingTheExchange()
    {
        // Arrange
        await _sut.FindAsync(Nasdaq, Apple);
        _clock.Advance(FinnhubSymbolCatalog.ListLifetime);
        _finnhub.RefuseNext("XNAS");

        // Act
        await _sut.FindAsync(Nasdaq, Apple);

        // Assert
        Assert.Contains(_logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("XNAS"));
    }

    [Fact]
    public async Task FindAsync_WhenARefreshIsRefused_TriesAgainOnlyAfterTheWindow()
    {
        // Arrange: the refresh is refused, then the clock moves to the last second of the window
        await _sut.FindAsync(Nasdaq, Apple);
        _clock.Advance(FinnhubSymbolCatalog.ListLifetime);
        _finnhub.RefuseNext("XNAS");
        await _sut.FindAsync(Nasdaq, Apple);
        _clock.Advance(FinnhubSymbolCatalog.FailureWindow - TimeSpan.FromSeconds(1));
        await _sut.FindAsync(Nasdaq, Apple);
        int requestsInsideTheWindow = _finnhub.RequestCount;
        _clock.Advance(TimeSpan.FromSeconds(1));

        // Act
        await _sut.FindAsync(Nasdaq, Apple);

        // Assert
        Assert.Equal(2, requestsInsideTheWindow);
        Assert.Equal(3, _finnhub.RequestCount);
    }

    #endregion

    #region WarmUpAsync

    [Fact]
    public async Task WarmUpAsync_WhenFinnhubAnswers_LoadsEverySupportedExchange()
    {
        // Act
        int loaded = await _sut.WarmUpAsync(CancellationToken.None);

        // Assert
        Assert.Equal(SupportedExchanges.All.Count, loaded);
        Assert.Equal(
            SupportedExchanges.All.Select(exchange => exchange.Value).Order().ToArray(),
            _finnhub.RequestedMics.Order().ToArray());
    }

    [Fact]
    public async Task WarmUpAsync_WhenFinnhubIsSlow_DownloadsOneExchangeAtATime()
    {
        // Arrange: slow responses, so overlapping downloads would show
        _finnhub.ResponseDelay = TimeSpan.FromMilliseconds(30);

        // Act
        await _sut.WarmUpAsync(CancellationToken.None);

        // Assert
        Assert.Equal(1, _finnhub.MaxConcurrentRequests);
    }

    [Fact]
    public async Task WarmUpAsync_WhenAnExchangeIsRefused_LoadsTheOthersAndCountsThem()
    {
        // Arrange
        _finnhub.RefuseNext("XNYS");

        // Act
        int loaded = await _sut.WarmUpAsync(CancellationToken.None);

        // Assert
        Assert.Equal(SupportedExchanges.All.Count - 1, loaded);
        Assert.Equal(SupportedExchanges.All.Count, _finnhub.RequestCount);
    }

    [Fact]
    public async Task WarmUpAsync_WhenAListIsAlreadyLoaded_SkipsItsDownload()
    {
        // Arrange
        await _sut.FindAsync(SupportedExchanges.NyseArca, Spy);

        // Act
        int loaded = await _sut.WarmUpAsync(CancellationToken.None);

        // Assert: every list is loaded, with one download each
        Assert.Equal(SupportedExchanges.All.Count, loaded);
        Assert.Equal(SupportedExchanges.All.Count, _finnhub.RequestCount);
    }

    [Fact]
    public async Task WarmUpAsync_WhenCancelled_Throws()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        // Act & Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _sut.WarmUpAsync(cancellation.Token));
    }

    #endregion
}
