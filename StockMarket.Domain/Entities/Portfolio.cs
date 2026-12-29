using StockMarket.Domain.ValueObjects;

namespace StockMarket.Domain.Entities;

/// <summary>
/// A user's named portfolio: its owner, its name, the currency its amounts are in, and when it was created.
/// </summary>
public sealed class Portfolio
{
    /// <summary>The most characters a name can have once trimmed; the column and the create form use it too.</summary>
    public const int NameMaxLength = 100;
    public Guid PortfolioId { get; private set; }
    public Guid UserId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public CurrencyCode Currency { get; private set; } = null!;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public IReadOnlyCollection<PortfolioTransaction> Transactions => _transactions.AsReadOnly();
    private readonly List<PortfolioTransaction> _transactions = new();

    private Portfolio() { } // EF Core
    /// <summary>
    /// Creates a portfolio for <paramref name="userId"/> with a new id. The name is trimmed, and
    /// <paramref name="createdAt"/> is stored as the same instant in UTC, whatever its offset.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="userId"/> is empty, or <paramref name="name"/> is blank or longer than
    /// <see cref="NameMaxLength"/> after trimming.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="currency"/> is null.</exception>
    public Portfolio(Guid userId, string name, CurrencyCode currency, DateTimeOffset createdAt)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId cannot be empty.", nameof(userId));
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(name, nameof(name));
        var trimmedName = name.Trim();
        if (trimmedName.Length > NameMaxLength)
        {
            throw new ArgumentException($"Name cannot exceed {NameMaxLength} characters.", nameof(name));
        }
        ArgumentNullException.ThrowIfNull(currency, nameof(currency));

        PortfolioId = Guid.CreateVersion7();
        UserId = userId;
        Name = trimmedName;
        Currency = currency;
        CreatedAtUtc = createdAt.ToUniversalTime();
    }

    public void RecordDeposit(Money amount, DateOnly date, DateTimeOffset recordedAt)
    {
        ArgumentNullException.ThrowIfNull(amount, nameof(amount));
        if (amount.Currency != Currency)
        {
            throw new ArgumentException("Amount currency does not match portfolio currency.", nameof(amount));
        }

        var highestSequence = _transactions.Count > 0 ? _transactions.Max(t => t.Sequence) : 0;
        var sequence = highestSequence + 1;

        var transaction = PortfolioTransaction.Deposit(PortfolioId, sequence, date, amount.Amount, recordedAt);
        _transactions.Add(transaction);
    }
}
