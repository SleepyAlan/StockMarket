namespace StockMarket.Application.Features.Watchlists.GetWatchlistDetails;

/// <summary>Asks for one of the signed-in user's watchlists.</summary>
/// <param name="WatchlistId">
/// Which watchlist, from the URL. There's deliberately no user id here: whose watchlist it must be comes from
/// <see cref="GetWatchlistDetailsHandler"/>, never from the request.
/// </param>
public sealed record GetWatchlistDetailsQuery(Guid WatchlistId);
