namespace StockMarket.Domain.Exceptions;

public sealed class StockAlreadyInWatchlistException : Exception
{
    public Guid WatchlistId { get; }
    public Guid StockListingId { get; }
    public StockAlreadyInWatchlistException(Guid watchlistId, Guid stockListingId) :
        base($"Stock listing '{stockListingId}' is already in watchlist '{watchlistId}'.")
    {
        WatchlistId = watchlistId;
        StockListingId = stockListingId;
    }
}
