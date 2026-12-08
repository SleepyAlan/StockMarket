namespace StockMarket.Domain.Exceptions;

public sealed class StockNotInWatchlistException : Exception
{
    public Guid WatchlistId { get; }
    public Guid StockListingId { get; }
    public StockNotInWatchlistException(Guid watchlistId, Guid stockListingId) :
        base($"Stock listing '{stockListingId}' is not in watchlist '{watchlistId}'.")
    {
        WatchlistId = watchlistId;
        StockListingId = stockListingId;
    }
}
