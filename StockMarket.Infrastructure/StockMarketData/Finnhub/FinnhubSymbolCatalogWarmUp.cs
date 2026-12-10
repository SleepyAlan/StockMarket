using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockMarket.Application.Common.Models;

namespace StockMarket.Infrastructure.StockMarketData.Finnhub;

/// <summary>
/// Loads the symbol catalogue's lists once, right after startup, so the first searches neither wait for the
/// downloads nor set them all off at once.
/// </summary>
/// <remarks>
/// Turned off with <c>Finnhub:WarmUpSymbolCatalog=false</c>. The integration tests turn it off, so they never call
/// Finnhub.
/// </remarks>
public sealed class FinnhubSymbolCatalogWarmUp : BackgroundService
{
    private readonly FinnhubSymbolCatalog _catalog;
    private readonly FinnhubOptions _options;
    private readonly ILogger<FinnhubSymbolCatalogWarmUp> _logger;

    public FinnhubSymbolCatalogWarmUp(
        FinnhubSymbolCatalog catalog,
        IOptions<FinnhubOptions> options,
        ILogger<FinnhubSymbolCatalogWarmUp> logger)
    {
        _catalog = catalog;
        _options = options.Value;
        _logger = logger;
    }
    /// <inheritdoc/>
    /// <remarks>
    /// Logs how many exchanges loaded. No exception escapes, because one escaping <c>ExecuteAsync</c> would stop the
    /// whole app; if the host stops part-way, the warm-up just ends.
    /// </remarks>
    protected override async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        await Task.Yield();
        if (!_options.WarmUpSymbolCatalog) return;

        try
        {
            int loaded = await _catalog.WarmUpAsync(cancellationToken);
            int total = SupportedExchanges.All.Count;
            string logMessage = "Symbol catalogue ready: {Loaded} of {Total} exchanges";

            if (loaded < total)  _logger.LogWarning(logMessage, loaded, total);
            else _logger.LogInformation(logMessage, loaded, total);
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to warm up Finnhub symbol catalog");
        }

    }
}
