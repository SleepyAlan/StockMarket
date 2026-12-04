using StockMarket.Application.Common.Exceptions;

namespace StockMarket.Web.Extensions;

/// <summary>
/// One logging rule for market-data outages, shared by the details page and the price-history API.
/// </summary>
public static class MarketDataLoggingExtensions
{
    /// <summary>
    /// Logs a failed market-data call with its exception attached. <see cref="MarketDataFailureReason.AccessDenied"/> is an
    /// error, because a rejected key or plan needs a person; any other reason is a warning, because it usually clears.
    /// </summary>
    /// <param name="logger">The calling controller's logger.</param>
    /// <param name="exception">The provider failure; its <see cref="MarketDataUnavailableException.Reason"/> picks the level.</param>
    /// <param name="operation">
    /// What was being attempted, e.g. "Get price history". It's logged as the structured <c>Operation</c> property.
    /// </param>
    public static void LogMarketDataUnavailable(
        this ILogger logger, 
        MarketDataUnavailableException exception, 
        string operation)
    {
        if (exception.Reason == MarketDataFailureReason.AccessDenied)
        {
            logger.LogError(exception,
                "{Operation} failed: {Provider} rejected the credentials",
                operation, exception.Provider);
        }
        else
        {
            logger.LogWarning(exception,
                "{Operation} unavailable: {Provider} {Reason}",
                operation, exception.Provider, exception.Reason);
        }
    }
}
