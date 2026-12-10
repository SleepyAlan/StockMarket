using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StockMarket.Application.Common.Models;
using StockMarket.Infrastructure.StockMarketData.Finnhub;
using StockMarket.Infrastructure.Tests.Helpers;

namespace StockMarket.Infrastructure.Tests.StockMarketData.Finnhub;

/// <summary>
/// The startup warm-up (5E1), run the way the host runs it: <c>StartAsync</c>, then the task that
/// <c>ExecuteAsync</c> returned (<c>ExecuteTask</c>), and <c>StopAsync</c> when the app shuts down.
/// </summary>
public sealed class FinnhubSymbolCatalogWarmUpTests
{
    private static readonly int ExchangeCount = SupportedExchanges.All.Count;

    private readonly FakeSymbolListHandler _finnhub = new();
    private readonly RecordingLogger<FinnhubSymbolCatalogWarmUp> _logger = new();
    private readonly FinnhubSymbolCatalog _catalog;

    public FinnhubSymbolCatalogWarmUpTests()
    {
        _catalog = new FinnhubSymbolCatalog(
            FinnhubTestServices.ScopesWithFinnhubClient(_finnhub),
            TimeProvider.System,
            NullLogger<FinnhubSymbolCatalog>.Instance);
    }

    private FinnhubSymbolCatalogWarmUp CreateSut(bool enabled = true) =>
        new(_catalog, Options.Create(new FinnhubOptions { WarmUpSymbolCatalog = enabled }), _logger);

    // Starts the service as the host does, then waits for ExecuteAsync to finish.
    private static async Task RunToEndAsync(FinnhubSymbolCatalogWarmUp sut)
    {
        await sut.StartAsync(CancellationToken.None);
        await sut.ExecuteTask!;
    }

    [Fact]
    public async Task ExecuteAsync_WhenDisabled_DownloadsNothing()
    {
        // Arrange
        var sut = CreateSut(enabled: false);

        // Act
        await RunToEndAsync(sut);

        // Assert
        Assert.Equal(0, _finnhub.RequestCount);
    }

    [Fact]
    public async Task ExecuteAsync_WhenEnabled_LoadsEverySupportedExchange()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        await RunToEndAsync(sut);

        // Assert
        Assert.Equal(
            SupportedExchanges.All.Select(exchange => exchange.Value).Order().ToArray(),
            _finnhub.RequestedMics.Order().ToArray());
    }

    [Fact]
    public async Task ExecuteAsync_WhenEveryExchangeLoads_LogsInformationWithTheCount()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        await RunToEndAsync(sut);

        // Assert
        Assert.Contains(_logger.Entries, entry =>
            entry.Level == LogLevel.Information && entry.Message.Contains($"{ExchangeCount} of {ExchangeCount}"));
        Assert.DoesNotContain(_logger.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task ExecuteAsync_WhenAnExchangeIsRefused_LogsAWarningWithTheCount()
    {
        // Arrange
        _finnhub.RefuseNext("XNYS");
        var sut = CreateSut();

        // Act
        await RunToEndAsync(sut);

        // Assert
        Assert.Contains(_logger.Entries, entry =>
            entry.Level == LogLevel.Warning && entry.Message.Contains($"{ExchangeCount - 1} of {ExchangeCount}"));
    }

    [Fact]
    public async Task ExecuteAsync_WhenADownloadFailsUnexpectedly_LogsItAndLetsTheHostRun()
    {
        // Arrange: failures like a bug would cause, not provider refusals
        foreach (var exchange in SupportedExchanges.All)
        {
            _finnhub.ThrowNext(exchange.Value, new InvalidOperationException("Unexpected failure."));
        }

        var sut = CreateSut();

        // Act
        var exception = await Record.ExceptionAsync(() => RunToEndAsync(sut));

        // Assert: an exception escaping ExecuteAsync would stop the whole app
        Assert.Null(exception);
        Assert.Contains(_logger.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTheHostStopsDuringTheWarmUp_EndsQuietly()
    {
        // Arrange: the first download is held, so the warm-up is still running
        _finnhub.Hold();
        var sut = CreateSut();
        await sut.StartAsync(CancellationToken.None);
        await _finnhub.WaitForRequestsAsync(1);

        // Act: StopAsync cancels the stopping token, then waits for ExecuteAsync (two seconds at most here)
        using var stopLimit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await sut.StopAsync(stopLimit.Token);

        // Assert
        Task? execution = sut.ExecuteTask;
        Assert.NotNull(execution);
        Assert.True(execution.IsCompleted, "ExecuteAsync should end when the host stops.");
        Assert.False(execution.IsFaulted);
        Assert.DoesNotContain(_logger.Entries, entry => entry.Level >= LogLevel.Warning);
        _finnhub.Release();
    }
}
