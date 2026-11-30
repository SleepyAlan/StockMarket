using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Common.Models.MarketData;

public sealed record HistoricalPriceSeries(
    StockReference Stock,
    CurrencyCode Currency,
    HistoricalPriceInterval Interval,
    PriceAdjustmentMode Adjustment,
    string Provider,
    MarketDataFeed Feed,
    IReadOnlyList<HistoricalPriceBar> Bars);
