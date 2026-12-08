using StockMarket.Domain.Exceptions;

namespace StockMarket.Domain.Entities;

/// <summary>
/// A user's named list of stock listings to follow, and the aggregate root for its items. Every change goes through
/// its methods, which keep the name valid and each listing in the list at most once.
/// </summary>
public class Watchlist
{
    public const int NameMaxLength = 100;
    public Guid WatchlistId { get; private set; }
    public Guid UserId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    private readonly List<WatchlistItem> _items = [];
    public IReadOnlyCollection<WatchlistItem> Items => _items.AsReadOnly();

    // For EF Core, which builds entities from rows without running the public constructor's checks.
    private Watchlist() { }

    /// <summary>Creates an empty watchlist for <paramref name="userId"/>, with a new id and the current time.</summary>
    /// <param name="userId">The owner.</param>
    /// <param name="name">The name. Surrounding spaces are trimmed.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="userId"/> is empty, or <paramref name="name"/> is blank or longer than
    /// <see cref="NameMaxLength"/> after trimming.
    /// </exception>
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

    /// <summary>Adds a listing to the watchlist; the new item records when it was added.</summary>
    /// <remarks>
    /// The unique index on (WatchlistId, StockListingId) backs up the duplicate check in the database.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="stockListingId"/> is empty.</exception>
    /// <exception cref="StockAlreadyInWatchlistException">The listing is already in the watchlist.</exception>
    public void AddStock(Guid stockListingId)
    {
        if (stockListingId == Guid.Empty)
        {
            throw new ArgumentException("Stock listing ID cannot be empty.", nameof(stockListingId));
        }
        if (_items.Any(item => item.StockListingId == stockListingId))
        {
            throw new StockAlreadyInWatchlistException(WatchlistId, stockListingId);
        }

        _items.Add(new WatchlistItem(WatchlistId, stockListingId));
    }

    /// <summary>Removes a listing from the watchlist.</summary>
    /// <exception cref="StockNotInWatchlistException">The listing isn't in the watchlist.</exception>
    public void RemoveStock(Guid stockListingId)
    {
        var itemToRemove = _items.FirstOrDefault(item => item.StockListingId == stockListingId)
            ?? throw new StockNotInWatchlistException(WatchlistId, stockListingId);
        _items.Remove(itemToRemove);
    }

    /// <summary>Changes the name, under the same rules as a new watchlist's name.</summary>
    /// <remarks>
    /// Whether the user already has a watchlist with that name is for the caller to check: only it can see the others.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <paramref name="newName"/> is blank, or longer than <see cref="NameMaxLength"/> after trimming.
    /// </exception>
    public void Rename(string newName)
    {
        var validatedName = ValidateName(newName, nameof(newName));
        Name = validatedName;
    }

    /// <summary>
    /// The one name rule for creating and renaming: not blank, and at most <see cref="NameMaxLength"/> characters once
    /// trimmed.
    /// </summary>
    /// <param name="name">The name as given.</param>
    /// <param name="paramName">The caller's parameter name, so the exception names the argument that was wrong.</param>
    /// <returns>The trimmed name.</returns>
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
