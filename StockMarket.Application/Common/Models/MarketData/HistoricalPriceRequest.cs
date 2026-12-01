namespace StockMarket.Application.Common.Models.MarketData;

/// <summary>
/// What a historical-price provider is asked for. Handlers verify the listing and normalize their own
/// query first, so a provider always receives a verified listing (with its currency) and UTC timestamps
/// with <see cref="FromUtc"/> before <see cref="ToUtc"/>.
/// </summary>
public sealed record HistoricalPriceRequest(
    VerifiedStockListing Listing,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    HistoricalPriceInterval Interval,
    PriceAdjustmentMode Adjustment);
