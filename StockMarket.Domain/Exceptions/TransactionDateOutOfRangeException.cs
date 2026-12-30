namespace StockMarket.Domain.Exceptions;

/// <summary>
/// A transaction's date is before <c>PortfolioTransaction.EarliestDate</c> (Jan 1, 1900) or after today in New York
/// when it's recorded. Thrown when a transaction is created; the deposit form shows the allowed range from
/// <see cref="Earliest"/> and <see cref="Latest"/>.
/// </summary>
public sealed class TransactionDateOutOfRangeException : Exception
{
    /// <summary>The date that was refused.</summary>
    public DateOnly Date { get; }
    /// <summary>The earliest date allowed.</summary>
    public DateOnly Earliest { get; }
    /// <summary>The latest date allowed: today in New York when the transaction was recorded.</summary>
    public DateOnly Latest { get; }
    public TransactionDateOutOfRangeException(DateOnly date, DateOnly earliest, DateOnly latest)
        : base($"Transaction date {date:O} is outside {earliest:O} to {latest:O}.")
    {
        Date = date;
        Earliest = earliest;
        Latest = latest;
    }
}
