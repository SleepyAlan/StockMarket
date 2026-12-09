using StockMarket.Application.Common.Models;

namespace StockMarket.Application.Features.Watchlists.GetWatchlistMemberships;

public sealed record GetWatchlistMembershipsQuery(StockReference Stock);
