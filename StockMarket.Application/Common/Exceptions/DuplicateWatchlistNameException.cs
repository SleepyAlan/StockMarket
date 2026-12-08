namespace StockMarket.Application.Common.Exceptions;

/// <summary>
/// The user already has a watchlist with this name. Thrown by <c>CreateWatchlistHandler</c> before anything is saved;
/// the watchlists page catches it and shows its own message under the name field.
/// </summary>
/// <remarks>
/// A type of its own, so callers catch exactly this case. EF Core throws <see cref="InvalidOperationException"/> when
/// it's misused, so catching that instead would report such a bug as a taken name.
/// </remarks>
public sealed class DuplicateWatchlistNameException : Exception
{
    /// <summary>The name that's taken, trimmed as the watchlist would have stored it.</summary>
    public string Name { get; }
    /// <summary>Creates the exception for a name the user already has.</summary>
    /// <param name="name">The trimmed name that's already in use.</param>
    public DuplicateWatchlistNameException(string name)
        : base($"A watchlist with the name '{name}' already exists.")
    {
        Name = name;
    }
}
