namespace StockMarket.Application.Common.Exceptions;

/// <summary>
/// The signed-in user has no watchlist with this id: it doesn't exist, or it belongs to someone else. Thrown by the
/// watchlist handlers before anything changes; the watchlists page answers 404.
/// </summary>
/// <remarks>
/// One type and one message for both cases on purpose, so nothing downstream can tell them apart and confirm that
/// someone else's id exists.
/// </remarks>
public sealed class WatchlistNotFoundException : Exception
{
    public Guid WatchlistId { get; }
    public WatchlistNotFoundException(Guid watchlistId)
        : base($"Watchlist '{watchlistId}' was not found.")
    {
        WatchlistId = watchlistId;
    }
}
