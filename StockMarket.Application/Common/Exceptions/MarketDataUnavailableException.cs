namespace StockMarket.Application.Common.Exceptions;

public sealed class MarketDataUnavailableException : Exception
{
    public MarketDataUnavailableException(
        string provider, MarketDataFailureReason reason,
        string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Provider = provider;
        Reason = reason;
    }

    public string Provider { get; }

    public MarketDataFailureReason Reason { get; }

    /// <summary>How long the provider asked callers to wait.</summary>
    public TimeSpan? RetryAfter { get; init; }
}


public enum MarketDataFailureReason
{
    /// <summary>The provider is down, timed out, or sent something that couldn't be read.</summary>
    Unavailable = 0,

    /// <summary>The provider's request quota was exceeded (HTTP 429).</summary>
    RateLimited = 1,

    /// <summary>
    /// The provider rejected the credentials or the plan (HTTP 401/403).
    /// A configuration problem, not a transient one.
    /// </summary>
    AccessDenied = 2
}