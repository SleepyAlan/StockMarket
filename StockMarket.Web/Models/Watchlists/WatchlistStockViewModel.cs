namespace StockMarket.Web.Models.Watchlists;

public sealed class WatchlistStockViewModel
{
    public required Guid StockListingId { get; init; }
    public required string Symbol { get; init; }
    public required string Mic { get; init; }
    public required string CompanyName { get; init; }
    public required string ExchangeName { get; init; }
    public required string AddedOn { get; init; }
}
