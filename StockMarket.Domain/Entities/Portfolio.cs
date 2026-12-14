using StockMarket.Domain.ValueObjects;

namespace StockMarket.Domain.Entities;

public sealed class Portfolio
{
    public const int NameMaxLength = 100;
    public Guid PortfolioId { get; private set; }
    public Guid UserId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public CurrencyCode Currency { get; private set; } = null!;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private Portfolio() { } // EF Core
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
}
