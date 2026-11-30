namespace StockMarket.Application.Common.Models.MarketData;

/// <summary>
/// What a historical-price provider is asked for. Handlers validate and normalize their own query
/// first, so a provider always receives UTC timestamps with <see cref="FromUtc"/> before <see cref="ToUtc"/>.
/// </summary>
public sealed record HistoricalPriceRequest(
    StockReference Stock,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    HistoricalPriceInterval Interval,
    PriceAdjustmentMode Adjustment);
