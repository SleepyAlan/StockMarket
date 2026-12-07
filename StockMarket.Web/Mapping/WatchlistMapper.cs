using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Web.Models.Watchlists;
using StockMarket.Web.Presentation;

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

    public static WatchlistDetailsViewModel ToDetailsViewModel(WatchlistDetails details)
    {
        ArgumentNullException.ThrowIfNull(details, nameof(details));

        return new WatchlistDetailsViewModel
        {
            Id = details.Id,
            Name = details.Name,
            Stocks = details.Stocks.Select(s => new WatchlistStockViewModel
            {
                StockListingId = s.StockListingId,
                Symbol = s.Symbol.Value,
                Mic = s.Exchange.Value,
                CompanyName = s.CompanyName,
                ExchangeName = ExchangeNames.For(s.Exchange.Value),
                AddedOn = MarketFormat.EasternDate(s.AddedAtUtc)
            }).ToList()
        };
    }
}
