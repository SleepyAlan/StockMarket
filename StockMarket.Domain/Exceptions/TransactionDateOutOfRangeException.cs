namespace StockMarket.Domain.Exceptions;

public sealed class TransactionDateOutOfRangeException : Exception
{
    public DateOnly Date { get; }
    public DateOnly Earliest { get; }
    public DateOnly Latest { get; }
    public TransactionDateOutOfRangeException(DateOnly date, DateOnly earliest, DateOnly latest)
        : base($"Transaction date {date:O} is outside {earliest:O} to {latest:O}.")
    {
        Date = date;
        Earliest = earliest;
        Latest = latest;
    }
}
