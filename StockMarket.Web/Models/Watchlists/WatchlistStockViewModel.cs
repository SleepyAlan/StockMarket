namespace StockMarket.Web.Models.Watchlists;

/// <summary>One row on a watchlist's page: a link to the stock's page and a Remove button.</summary>
public sealed class WatchlistStockViewModel
{
    /// <summary>The listing's id, which identifies this stock within the watchlist.</summary>
    public required Guid StockListingId { get; init; }
    /// <summary>The ticker, such as "BRK.B"; also the last part of the stock page's URL.</summary>
    public required string Symbol { get; init; }
    /// <summary>The exchange's MIC, such as "XNYS", for the stock page's URL.</summary>
    public required string Mic { get; init; }
    /// <summary>The issuer's name. A long one is cut off with an ellipsis on the page.</summary>
    public required string CompanyName { get; init; }
    /// <summary>The exchange's display name, such as "NYSE".</summary>
    public required string ExchangeName { get; init; }
    /// <summary>When the stock was added, as a New York date: "Dec 5, 2026".</summary>
    public required string AddedOn { get; init; }
}
