namespace StockMarket.Application.Common.Models.MarketData;

public enum PriceAdjustmentMode
{
    Raw,
    SplitAdjusted,
    DividendAdjusted,
    SpinOffAdjusted,
    SplitDividendAndSpinOffAdjusted
}
