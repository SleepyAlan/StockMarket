using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Watchlists;

namespace StockMarket.Application.Features.Watchlists.GetWatchlistMemberships;

/// <summary>
/// Reads the signed-in user's watchlists for the stock page's Add menu, each marked with whether it already holds the
/// stock: the ownership rule for this read.
/// </summary>
/// <remarks>
/// Whose watchlists always comes from <see cref="ICurrentUserService"/>, never from the request.
/// </remarks>
public sealed class GetWatchlistMembershipsHandler
{
    private readonly IWatchlistQueries _watchlistQueries;
    private readonly ICurrentUserService _currentUser;

    public GetWatchlistMembershipsHandler(
        IWatchlistQueries watchlistQueries,
        ICurrentUserService currentUser)
    {
        _watchlistQueries = watchlistQueries;
        _currentUser = currentUser;
    }

    /// <summary>The user's watchlists, A to Z, each saying whether it holds the query's stock.</summary>
    /// <returns>The query port's answer as it is; an empty list when the user has no watchlists.</returns>
    /// <exception cref="UnauthorizedAccessException">No user is signed in.</exception>
    public async Task<IReadOnlyList<WatchlistMembership>> HandleAsync(
        GetWatchlistMembershipsQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query, nameof(query));
        ArgumentNullException.ThrowIfNull(query.Stock, nameof(query.Stock));

        var userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("User must be authenticated.");

        return await _watchlistQueries
            .GetMembershipsAsync(userId, query.Stock, cancellationToken);
    }
}
