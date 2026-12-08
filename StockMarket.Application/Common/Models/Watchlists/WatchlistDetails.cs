namespace StockMarket.Application.Common.Models.Watchlists;

/// <summary>
/// One watchlist as its page shows it: the name and the stocks in it.
/// </summary>
/// <remarks>
/// A read model, built by <c>IWatchlistQueries.GetDetailsAsync</c> only for a watchlist the user owns. It carries no
/// owner id on purpose: the query has already settled ownership, so nothing downstream needs to check it again.
/// </remarks>
/// <param name="Id">The watchlist's id, as in its URL.</param>
/// <param name="Name">The name, trimmed.</param>
/// <param name="Stocks">The stocks, sorted by symbol, then exchange; empty when the watchlist has none.</param>
public sealed record WatchlistDetails(
    Guid Id,
    string Name,
    IReadOnlyList<WatchlistStock> Stocks);
