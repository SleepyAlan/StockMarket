using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Common.Models.MarketData;

public sealed record StockQuote(
    StockReference Stock,
    Money Price,
    Money? PreviousClose,
    DateTimeOffset AtThisTimeUtc,
    string Provider,
    MarketDataDelay Delay);
