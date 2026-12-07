namespace StockMarket.Web.Models.Watchlists;

public sealed class WatchlistDetailsViewModel
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyList<WatchlistStockViewModel> Stocks { get; init; }
}
