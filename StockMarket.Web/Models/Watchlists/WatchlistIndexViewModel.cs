namespace StockMarket.Web.Models.Watchlists;

public sealed class WatchlistIndexViewModel
{
    public required IReadOnlyList<WatchlistSummaryViewModel> Watchlists { get; init; }
    public required CreateWatchlistInput NewWatchlist { get; init; }
}
