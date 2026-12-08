using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Watchlists;

namespace StockMarket.Application.Features.Watchlists.GetWatchlistDetails;

/// <summary>
/// Reads one watchlist for its page, but only if it belongs to the signed-in user: the ownership rule for reads.
/// </summary>
/// <remarks>
/// The route only says which watchlist. Whose it must be always comes from <see cref="ICurrentUserService"/>, so
/// changing the id in the URL can't reach someone else's watchlist.
/// </remarks>
public sealed class GetWatchlistDetailsHandler
{
    private readonly IWatchlistQueries _watchlistQueries;
    private readonly ICurrentUserService _currentUser;

    public GetWatchlistDetailsHandler(
        IWatchlistQueries watchlistQueries,
        ICurrentUserService currentUser)
    {
        _watchlistQueries = watchlistQueries;
        _currentUser = currentUser;
    }

    /// <summary>The watchlist with its stocks, or null when the user has no watchlist with that id.</summary>
    /// <returns>
    /// Null both when the watchlist doesn't exist and when it belongs to someone else. The controller answers 404 to
    /// both, so guessing ids reveals nothing.
    /// </returns>
    /// <exception cref="UnauthorizedAccessException">
    /// No user is signed in. <c>[Authorize]</c> on the controller keeps this from happening; this check is the
    /// backstop.
    /// </exception>
    public async Task<WatchlistDetails?> HandleAsync(
        GetWatchlistDetailsQuery query,
        CancellationToken cancellationToken = default)
    {
        // Validate input
        ArgumentNullException.ThrowIfNull(query, nameof(query));
        if (query.WatchlistId == Guid.Empty) return null;

        var userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("User must be authenticated.");

        return await _watchlistQueries.GetDetailsAsync(
            userId,
            query.WatchlistId,
            cancellationToken);
    }
}
