using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Web.Models.Watchlists;

namespace StockMarket.Web.Mapping;

public static class WatchlistMapper
{
    public static WatchlistIndexViewModel ToIndexViewModel(
        IReadOnlyList<WatchlistSummary> watchlists,
        CreateWatchlistInput newWatchlist)
    {
        ArgumentNullException.ThrowIfNull(watchlists);
        ArgumentNullException.ThrowIfNull(newWatchlist);
        return new WatchlistIndexViewModel
        {
            Watchlists = watchlists.Select(w => new WatchlistSummaryViewModel
            {
                Id = w.Id,
                Name = w.Name,
                StockCount = w.StockCount
            }).ToList(),
            NewWatchlist = newWatchlist
        };
    }
}
