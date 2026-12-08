namespace StockMarket.Application.Common.Exceptions;

/// <summary>
/// No stock listing has this id. Thrown by <c>AddStockToWatchlistHandler</c> before anything is saved.
/// </summary>
public sealed class StockListingNotFoundException : Exception
{
    public Guid StockListingId { get; }
    public StockListingNotFoundException(Guid stockListingId)
        : base($"Stock listing '{stockListingId}' was not found.")
    {
        StockListingId = stockListingId;
    }
}
