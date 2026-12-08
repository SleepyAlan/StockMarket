using StockMarket.Application.Common.Models;

namespace StockMarket.Application.Common.Exceptions;

/// <summary>
/// There's no listing for this stock: the catalogue doesn't list the symbol on that exchange, or the exchange isn't one
/// of the supported ones. Thrown by <c>ResolveOrRegisterStockListingHandler</c> before anything is registered; adding
/// the stock to a watchlist then answers 404.
/// </summary>
/// <remarks>
/// It carries the stock the caller asked for, not an id: a stock that nobody has added yet has no listing, so no id.
/// </remarks>
public sealed class StockListingNotFoundException : Exception
{
    public StockReference Stock { get; }

    public StockListingNotFoundException(StockReference stock)
        : base($"Stock listing '{stock.Symbol}' on '{stock.Exchange}' was not found.")
    {
        Stock = stock;
    }
}
