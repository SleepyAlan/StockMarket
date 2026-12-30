using StockMarket.Domain.Exceptions;
using StockMarket.Domain.Services;

namespace StockMarket.Domain.Entities;

/// <summary>
/// One entry in a portfolio's ledger; so far the only kind is a deposit. They're created through
/// <see cref="Portfolio"/>, which numbers them, and the checks here run for every one.
/// </summary>
/// <remarks>
/// Amounts are in the portfolio's currency, in whole cents. <see cref="Sequence"/> counts from 1 in the order the
/// transactions were recorded, not by <see cref="Date"/>; the unique index on (PortfolioId, Sequence) backs it up.
/// </remarks>
public sealed class PortfolioTransaction
{
    /// <summary>Amounts are whole cents. The deposit form allows the same number of decimals.</summary>
    public const int AmountDecimalPlaces = 2;
    /// <summary>The largest amount one transaction can have. The deposit form's range must say the same.</summary>
    public const decimal MaxAmount = 999_999_999.99m;
    /// <summary>
    /// The earliest date a transaction can have. It catches a year typed as 26, which a date box sends as 0026.
    /// </summary>
    public static readonly DateOnly EarliestDate = new(1900, 1, 1);   // Jan 1, 1900

    public Guid PortfolioTransactionId { get; private set; }
    public Guid PortfolioId { get; private set; }
    public PortfolioTransactionType Type { get; private set; }
    /// <summary>The day the user gave for the transaction.</summary>
    public DateOnly Date { get; private set; }
    /// <summary>The transaction's place in its portfolio's ledger: 1, 2, 3 and so on, in the order recorded.</summary>
    public int Sequence { get; private set; }
    public decimal Amount { get; private set; }     // in the portfolio's currency (D6)
    /// <summary>When the transaction was recorded, in UTC. Not the same as <see cref="Date"/>.</summary>
    public DateTimeOffset RecordedAtUtc { get; private set; }

    private PortfolioTransaction() { }

    /// <summary>The checks every transaction shares, whatever its type. The factory methods call it.</summary>
    private PortfolioTransaction(Guid portfolioId, PortfolioTransactionType type, int sequence, DateOnly date, decimal amount, DateTimeOffset recordedAt)
    {
        if (amount <= 0 || amount > MaxAmount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), $"Amount must be greater than zero and less than or equal to {MaxAmount}.");
        }
        // A fraction of a cent throws ArgumentException.
        if (decimal.Round(amount, AmountDecimalPlaces) != amount)
        {
            throw new ArgumentException($"Amount cannot have more than {AmountDecimalPlaces} decimal places.", nameof(amount));
        }

        if (date < EarliestDate || date > MarketTime.TradingDate(recordedAt))
        {
            throw new TransactionDateOutOfRangeException(date, EarliestDate, MarketTime.TradingDate(recordedAt));
        }

        PortfolioTransactionId = Guid.CreateVersion7();
        PortfolioId = portfolioId;
        Type = type;
        Sequence = sequence;
        Date = date;
        Amount = amount;
        RecordedAtUtc = recordedAt.ToUniversalTime();
    }

    /// <summary>
    /// A deposit of <paramref name="amount"/> into the portfolio, dated <paramref name="date"/>, with a new
    /// version-7 id. <paramref name="recordedAt"/> is stored as the same instant in UTC.
    /// </summary>
    /// <remarks>
    /// Internal, so code outside the domain can't create one; <see cref="Portfolio.RecordDeposit"/> calls it and
    /// supplies the number.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="amount"/> is zero or less, or more than <see cref="MaxAmount"/>.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="amount"/> has a fraction of a cent.</exception>
    /// <exception cref="TransactionDateOutOfRangeException">
    /// <paramref name="date"/> is before <see cref="EarliestDate"/> or after today in New York at
    /// <paramref name="recordedAt"/>. Today itself is allowed.
    /// </exception>
    internal static PortfolioTransaction Deposit(
        Guid portfolioId, int sequence, DateOnly date, decimal amount, DateTimeOffset recordedAt)
    {
        return new PortfolioTransaction(portfolioId, PortfolioTransactionType.Deposit, sequence, date, amount, recordedAt);
    }
}
