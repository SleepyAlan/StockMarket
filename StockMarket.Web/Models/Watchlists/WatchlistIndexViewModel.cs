namespace StockMarket.Web.Models.Watchlists;

/// <summary>Everything /watchlists renders: the user's watchlists and the create form's input.</summary>
public sealed class WatchlistIndexViewModel
{
    /// <summary>The user's watchlists, A to Z.</summary>
    public required IReadOnlyList<WatchlistSummaryViewModel> Watchlists { get; init; }
    /// <summary>
    /// The form's input: empty on a visit, as posted after a failed create. The view renders it through a partial of
    /// its own, so the field posts as "Name".
    /// </summary>
    public required CreateWatchlistInput NewWatchlist { get; init; }
}
