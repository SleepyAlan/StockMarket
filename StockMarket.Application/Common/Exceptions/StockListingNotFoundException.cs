using StockMarket.Application.Common.Models;

namespace StockMarket.Application.Common.Exceptions;

/// <summary>
/// No stock listing has this id. Thrown by <c>AddStockToWatchlistHandler</c> before anything is saved.
/// </summary>
public sealed class StockListingNotFoundException : Exception
{
    public StockReference Stock { get; }
    // Message: Stock listing 'ZZZZ' on 'XNAS' was not found.
    public StockListingNotFoundException(StockReference stock)
        : base($"Stock listing '{stock.Symbol}' on '{stock.Exchange}' was not found.")
    {
        Stock = stock;
    }
}
