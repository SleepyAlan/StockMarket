namespace StockMarket.Web.Models.Watchlists;

public sealed class WatchlistSummaryViewModel
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required int StockCount { get; init; }
    public string StockCountText => StockCount switch
    {
        0 => "No stocks",
        1 => "1 stock",
        _ => $"{StockCount} stocks"
    };
}
