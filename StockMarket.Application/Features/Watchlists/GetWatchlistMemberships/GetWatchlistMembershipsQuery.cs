using StockMarket.Application.Common.Models;

namespace StockMarket.Application.Features.Watchlists.GetWatchlistMemberships;

/// <summary>Asks which of the signed-in user's watchlists hold a stock.</summary>
/// <param name="Stock">
/// The stock, by exchange and symbol. There's deliberately no user id here: whose watchlists comes from
/// <see cref="GetWatchlistMembershipsHandler"/>, never from the request.
/// </param>
public sealed record GetWatchlistMembershipsQuery(StockReference Stock);
