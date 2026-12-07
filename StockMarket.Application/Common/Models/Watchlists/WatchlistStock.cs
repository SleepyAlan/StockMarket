using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Common.Models.Watchlists;

public sealed record WatchlistStock(
    Guid StockListingId,
    TickerSymbol Symbol,
    ExchangeCode Exchange,
    string CompanyName,
    DateTimeOffset AddedAtUtc);
