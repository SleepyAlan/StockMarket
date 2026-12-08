using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Common.Models.Watchlists;

/// <summary>
/// One stock in a watchlist, joined from the watchlist item, the listing and its company.
/// </summary>
/// <param name="StockListingId">The listing's id, which identifies this stock within the watchlist.</param>
/// <param name="Symbol">The ticker, as stored on the listing.</param>
/// <param name="Exchange">The listing's exchange (MIC). With the symbol, it makes the stock page's URL.</param>
/// <param name="CompanyName">The issuer's name.</param>
/// <param name="AddedAtUtc">When the stock was added to this watchlist.</param>
public sealed record WatchlistStock(
    Guid StockListingId,
    TickerSymbol Symbol,
    ExchangeCode Exchange,
    string CompanyName,
    DateTimeOffset AddedAtUtc);
