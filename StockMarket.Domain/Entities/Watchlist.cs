namespace StockMarket.Domain.Entities;

public class Watchlist
{
    public const int NameMaxLength = 100;
    public Guid WatchlistId { get; private set; }
    public Guid UserId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    private readonly List<WatchlistItem> _items = [];

    public IReadOnlyCollection<WatchlistItem> Items => _items.AsReadOnly();

    private Watchlist() { }

    public Watchlist(Guid userId, string name)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User ID cannot be empty.", nameof(userId));
        }
        var validatedName = ValidateName(name, nameof(name));

        WatchlistId = Guid.CreateVersion7();
        UserId = userId;
        Name = validatedName;
        CreatedAtUtc = DateTimeOffset.UtcNow;
    }

    public void AddStock(Guid stockListingId)
    {
        if (stockListingId == Guid.Empty)
        {
            throw new ArgumentException("Stock listing ID cannot be empty.", nameof(stockListingId));
        }
        if (_items.Any(item => item.StockListingId == stockListingId))
        {
            throw new InvalidOperationException("Stock listing is already in the watchlist.");
        }

        _items.Add(new WatchlistItem(WatchlistId, stockListingId));
    }

    public void RemoveStock(Guid stockListingId)
    {
        var itemToRemove = _items.FirstOrDefault(item => item.StockListingId == stockListingId)
            ?? throw new InvalidOperationException("Stock listing is not in the watchlist.");
        _items.Remove(itemToRemove);
    }

    public void Rename(string newName)
    {
        var validatedName = ValidateName(newName, nameof(newName));
        Name = validatedName;
    }

    private static string ValidateName(string name, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name, paramName);

        var trimmedName = name.Trim();
        if (trimmedName.Length > NameMaxLength)
        {
            throw new ArgumentException($"Name cannot exceed {NameMaxLength} characters.", paramName);
        }
        return trimmedName;
    }
}
