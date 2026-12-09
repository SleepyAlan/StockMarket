namespace StockMarket.Application.Common.Models.Watchlists;

/// <summary>
/// One of the user's watchlists as the stock page's Add menu needs it: its id and name, and whether it already holds
/// the stock the page is about.
/// </summary>
/// <remarks>
/// Built by <c>IWatchlistQueries.GetMembershipsAsync</c>, which has already settled ownership, so like
/// <see cref="WatchlistDetails"/> it carries no owner id.
/// </remarks>
public sealed record WatchlistMembership(Guid Id, string Name, bool ContainsStock);
