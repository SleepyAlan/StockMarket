namespace StockMarket.Application.Common.Models.MarketData;

public sealed record HistoricalPriceBar(
    DateTimeOffset TimestampUtc,
    decimal Open,
    decimal High,
    decimal Low,
    decimal Close,
    long Volume);
