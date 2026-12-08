namespace StockMarket.Domain.Exceptions;

/// <summary>
/// The listing is already in the watchlist. Thrown by <c>Watchlist.AddStock</c>, which keeps each listing in a
/// watchlist at most once.
/// </summary>
public sealed class StockAlreadyInWatchlistException : Exception
{
    public Guid WatchlistId { get; }
    public Guid StockListingId { get; }
    public StockAlreadyInWatchlistException(Guid watchlistId, Guid stockListingId)
        : base($"Stock listing '{stockListingId}' is already in watchlist '{watchlistId}'.")
    {
        WatchlistId = watchlistId;
        StockListingId = stockListingId;
    }
}
