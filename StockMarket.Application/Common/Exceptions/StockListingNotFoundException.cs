namespace StockMarket.Application.Common.Exceptions;

public sealed class StockListingNotFoundException : Exception
{
    public Guid StockListingId { get; }
    public StockListingNotFoundException(Guid stockListingId)
        : base($"Stock listing '{stockListingId}' was not found.")
    {
        StockListingId = stockListingId;
    }
}
