namespace StockMarket.Application.Common.Exceptions;

public sealed class WatchlistNotFoundException : Exception
{
    public Guid WatchlistId { get; }
    public WatchlistNotFoundException(Guid watchlistId)
        :base($"Watchlist '{watchlistId}' was not found.")
    {
        WatchlistId = watchlistId;
    }
}
