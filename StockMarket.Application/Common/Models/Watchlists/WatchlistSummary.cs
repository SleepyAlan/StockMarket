namespace StockMarket.Application.Common.Models.Watchlists;

public sealed record WatchlistSummary(
    Guid Id,
    string Name,
    int StockCount,
    DateTimeOffset CreatedAtUtc);
