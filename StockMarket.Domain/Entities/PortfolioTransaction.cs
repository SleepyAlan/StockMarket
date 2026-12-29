using StockMarket.Domain.Exceptions;
using StockMarket.Domain.Services;

namespace StockMarket.Domain.Entities;

public sealed class PortfolioTransaction
{
    public const int AmountDecimalPlaces = 2;
    public const decimal MaxAmount = 999_999_999.99m;
    public static readonly DateOnly EarliestDate = new(1900, 1, 1);   // Jan 1, 1900

    public Guid PortfolioTransactionId { get; private set; }
    public Guid PortfolioId { get; private set; }
    public PortfolioTransactionType Type { get; private set; }
    public DateOnly Date { get; private set; }
    public int Sequence { get; private set; }
    public decimal Amount { get; private set; }     // in the portfolio's currency (D6)
    public DateTimeOffset RecordedAtUtc { get; private set; }

    private PortfolioTransaction() { }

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

    internal static PortfolioTransaction Deposit(
        Guid portfolioId, int sequence, DateOnly date, decimal amount, DateTimeOffset recordedAt)
    {
        return new PortfolioTransaction(portfolioId, PortfolioTransactionType.Deposit, sequence, date, amount, recordedAt);
    }
}
