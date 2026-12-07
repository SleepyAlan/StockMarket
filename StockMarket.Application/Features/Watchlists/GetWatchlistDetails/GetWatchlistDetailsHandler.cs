using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Watchlists;

namespace StockMarket.Application.Features.Watchlists.GetWatchlistDetails;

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
