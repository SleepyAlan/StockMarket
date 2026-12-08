namespace StockMarket.Web.Models.Watchlists;

/// <summary>One row on /watchlists: a watchlist's name and how many stocks it holds.</summary>
public sealed class WatchlistSummaryViewModel
{
    /// <summary>The watchlist's id, for the row's link to its page.</summary>
    public required Guid Id { get; init; }
    /// <summary>The watchlist's name.</summary>
    public required string Name { get; init; }
    /// <summary>How many stocks the watchlist holds.</summary>
    public required int StockCount { get; init; }
    /// <summary>"No stocks", "1 stock" or "12 stocks".</summary>
    public string StockCountText => StockCount switch
    {
        0 => "No stocks",
        1 => "1 stock",
        _ => $"{StockCount} stocks"
    };
}
