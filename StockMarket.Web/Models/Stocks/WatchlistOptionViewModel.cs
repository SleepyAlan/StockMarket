namespace StockMarket.Web.Models.Stocks;

public sealed class WatchlistOptionViewModel
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required bool ContainsStock { get; init; }
}
