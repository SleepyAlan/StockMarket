using StockMarket.Domain.ValueObjects;

namespace StockMarket.Domain.Entities;

/// <summary>
/// A user's named portfolio: its owner, its name, the currency its amounts are in, and when it was created. It's
/// also the aggregate root for its transactions: they're recorded only through its methods, which number them and
/// check their currency.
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
    /// <summary>
    /// The ledger, as a read-only view of the private list EF Core fills. Sort by <c>Sequence</c> for its order.
    /// </summary>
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

    /// <summary>
    /// Records a deposit of <paramref name="amount"/> dated <paramref name="date"/>, numbered one past the highest
    /// sequence so far (1 for the first). <paramref name="recordedAt"/> is when it's recorded, which also decides what
    /// today in New York is.
    /// </summary>
    /// <remarks>
    /// Numbering from the highest number, not the count, keeps numbers unique once transactions can be deleted. A
    /// refused deposit adds nothing and uses up no number.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="amount"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="amount"/> isn't in the portfolio's currency, or has a fraction of a cent.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The amount is zero or less, or more than <see cref="PortfolioTransaction.MaxAmount"/>.
    /// </exception>
    /// <exception cref="StockMarket.Domain.Exceptions.TransactionDateOutOfRangeException">
    /// <paramref name="date"/> is before <see cref="PortfolioTransaction.EarliestDate"/> or after today in New York.
    /// </exception>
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
