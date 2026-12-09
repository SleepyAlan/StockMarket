namespace StockMarket.Web.Models.Stocks;

/// <summary>
/// One watchlist in the stock header's Add menu: its id for the add form's URL, its name, and whether it already holds
/// this stock, in which case the menu shows it checked instead of as a form.
/// </summary>
public sealed class WatchlistOptionViewModel
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required bool ContainsStock { get; init; }
}
