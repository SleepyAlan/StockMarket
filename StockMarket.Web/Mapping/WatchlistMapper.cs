using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Web.Models.Watchlists;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Mapping;

/// <summary>Turns watchlist read models into the view models the watchlist pages render.</summary>
public static class WatchlistMapper
{
    /// <summary>
    /// The list page's model. Keeps the watchlists in the order given (the query sorts them) and carries the form's
    /// input through, so a failed create shows what was typed.
    /// </summary>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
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

    /// <summary>
    /// A watchlist page's model: for each stock, the symbol and MIC its link needs, the exchange's display name, and
    /// the date it was added as a New York date, like every other date in the app.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="details"/> is null.</exception>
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
