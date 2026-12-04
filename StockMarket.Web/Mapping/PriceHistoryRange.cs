using StockMarket.Web.Presentation;

namespace StockMarket.Web.Mapping;

public static class PriceHistoryRange
{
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
