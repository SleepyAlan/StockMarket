namespace StockMarket.Web.Models.Watchlists;

/// <summary>Everything a watchlist's page renders.</summary>
public sealed class WatchlistDetailsViewModel
{
    /// <summary>The watchlist's id, for the page's own forms.</summary>
    public required Guid Id { get; init; }
    /// <summary>The name, shown as the heading and in the page title.</summary>
    public required string Name { get; init; }
    /// <summary>
    /// The stocks, sorted by symbol, then exchange. When it's empty, the page shows its "no stocks yet" state.
    /// </summary>
    public required IReadOnlyList<WatchlistStockViewModel> Stocks { get; init; }
}
