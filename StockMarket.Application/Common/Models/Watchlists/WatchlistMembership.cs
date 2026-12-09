namespace StockMarket.Application.Common.Models.Watchlists;

public sealed record WatchlistMembership(Guid Id, string Name, bool ContainsStock);
