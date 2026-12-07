namespace StockMarket.Application.Common.Models.Watchlists;

public sealed record WatchlistDetails(
    Guid Id,
    string Name,
    IReadOnlyList<WatchlistStock> Stocks);
