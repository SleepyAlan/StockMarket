using StockMarket.Application.Common.Exceptions;

namespace StockMarket.Web.Extensions;

public static class MarketDataLoggingExtensions
{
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
