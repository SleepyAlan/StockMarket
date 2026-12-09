using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Watchlists;

namespace StockMarket.Application.Features.Watchlists.GetWatchlistMemberships;

public sealed class GetWatchlistMembershipsHandler
{
    private readonly IWatchlistQueries _watchlist;
    private readonly ICurrentUserService _user;

    public GetWatchlistMembershipsHandler(
        IWatchlistQueries watchlistQueries,
        ICurrentUserService currentUser)
    {
        _watchlist = watchlistQueries;
        _user = currentUser;
    }

    public async Task<IReadOnlyList<WatchlistMembership>> HandleAsync(
        GetWatchlistMembershipsQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query, nameof(query));
        ArgumentNullException.ThrowIfNull(query.Stock, nameof(query.Stock));

        var userId = _user.UserId
            ?? throw new UnauthorizedAccessException("User must be authenticated.");

        return await _watchlist
            .GetMembershipsAsync(userId, query.Stock, cancellationToken);
    }
}
