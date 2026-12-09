using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.Watchlists;

namespace StockMarket.Application.Abstractions.Persistence;

/// <summary>
/// Read-only questions about watchlists, answered straight from the database for display. Changes go through
/// <see cref="IWatchlistRepository"/> and the <c>Watchlist</c> aggregate instead.
/// </summary>
public interface IWatchlistQueries
{
    /// <summary>The user's watchlists, A to Z by name (ignoring case), each with its number of stocks.</summary>
    /// <param name="userId">The owner; only their watchlists come back.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    Task<IReadOnlyList<WatchlistSummary>> GetByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// One watchlist with its stocks, if it belongs to <paramref name="userId"/>. A watchlist that doesn't exist and
    /// one that belongs to someone else get the same answer, null, so callers can't tell them apart.
    /// </summary>
    /// <param name="userId">
    /// Whose watchlist it must be: the signed-in user, never a value taken from the request.
    /// </param>
    /// <param name="watchlistId">Which watchlist, usually from the URL.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <returns>
    /// The watchlist with its stocks sorted by symbol, then exchange (an empty list when it has none), or null.
    /// </returns>
    Task<WatchlistDetails?> GetDetailsAsync(
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The user's watchlists, A to Z by name (ignoring case), each saying whether it holds <paramref name="stock"/>.
    /// </summary>
    /// <param name="userId">The owner; only their watchlists come back.</param>
    /// <param name="stock">
    /// The stock, by exchange and symbol. A stock nobody has added has no listing yet, so every watchlist says no.
    /// </param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>One entry per watchlist; an empty list when the user has none.</returns>
    Task<IReadOnlyList<WatchlistMembership>> GetMembershipsAsync(
        Guid userId,
        StockReference stock,
        CancellationToken cancellationToken = default);
}
