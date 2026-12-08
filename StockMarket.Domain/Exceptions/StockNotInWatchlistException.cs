namespace StockMarket.Domain.Exceptions;

/// <summary>
/// The listing isn't in the watchlist. Thrown by <c>Watchlist.RemoveStock</c>, including for an empty id, which is
/// never in the list.
/// </summary>
public sealed class StockNotInWatchlistException : Exception
{
    public Guid WatchlistId { get; }
    public Guid StockListingId { get; }
    public StockNotInWatchlistException(Guid watchlistId, Guid stockListingId)
        : base($"Stock listing '{stockListingId}' is not in watchlist '{watchlistId}'.")
    {
        WatchlistId = watchlistId;
        StockListingId = stockListingId;
    }
}
