using StockMarket.Application.Common.Models.Watchlists;

namespace StockMarket.Web.Models.Home;

public sealed class HomeViewModel
{
    // null = signed out; empty list = signed in with no watchlists yet
    public IReadOnlyList<WatchlistSummary>? Watchlists { get; init; }
}
