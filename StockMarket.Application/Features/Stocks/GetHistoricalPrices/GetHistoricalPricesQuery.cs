using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;

namespace StockMarket.Application.Features.Stocks.GetHistoricalPrices;

public sealed record GetHistoricalPricesQuery(
    StockReference Stock,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    HistoricalPriceInterval Interval,
    PriceAdjustmentMode Adjustment = PriceAdjustmentMode.Raw);
