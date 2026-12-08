using StockMarket.Application.Common.Models;

namespace StockMarket.Application.Features.Watchlists.AddStockToWatchlist;

public sealed record AddStockToWatchlistCommand(Guid WatchlistId, StockReference Stock);
