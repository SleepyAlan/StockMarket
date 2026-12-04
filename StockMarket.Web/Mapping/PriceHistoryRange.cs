using StockMarket.Web.Presentation;

namespace StockMarket.Web.Mapping;

/// <summary>
/// Turns a chart range button into the UTC window the price-history query expects. It never reads the clock:
/// the controller passes "now" in, so tests can pick any instant.
/// </summary>
public static class PriceHistoryRange
{
    /// <summary>
    /// The window for <paramref name="range"/>: from midnight New York time on the New York date that many months
    /// before <paramref name="nowUtc"/>, up to <paramref name="nowUtc"/>.
    /// </summary>
    /// <param name="range">
    /// "1M", "3M", "1Y" or "5Y", matched exactly: the same list <see cref="StockMarket.Web.Models.Stocks.PriceHistoryInput"/> allows.
    /// </param>
    /// <param name="nowUtc">The current instant, normally from <see cref="TimeProvider.GetUtcNow"/>.</param>
    /// <returns>
    /// Both ends in UTC. The start takes its own date's offset, so a window that crosses daylight saving still starts at
    /// midnight, and month ends clamp (Mar 31 minus one month is Feb 28).
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="range"/> isn't one of the four values.</exception>
    public static (DateTimeOffset FromUtc, DateTimeOffset ToUtc) For(string range, DateTimeOffset nowUtc)
    {   
        int rangeMonths = range switch
        {
            "1M" => -1,
            "3M" => -3,
            "1Y" => -12,
            "5Y" => -60,
            _ => throw new ArgumentOutOfRangeException(nameof(range), range, "Range must be 1M, 3M, 1Y or 5Y.")
        };
        var fromNewYork = MarketTime.TradingDate(nowUtc).AddMonths(rangeMonths);
        return (MarketTime.StartOfDay(fromNewYork).ToUniversalTime(), nowUtc);
    }
}
