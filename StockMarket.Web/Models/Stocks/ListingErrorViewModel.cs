using StockMarket.Application.Common.Exceptions;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Models.Stocks;

public sealed class ListingErrorViewModel
{
    public required ListingErrorKind Kind { get; init; }
    public required string Symbol { get; init => field = value.Trim().ToUpperInvariant(); }
    public required string ExchangeName { get; init; }
    public string? Message { get; init; }
    public string Title => Kind switch
    {
        ListingErrorKind.NotFound => $"No listing for {Symbol} on {ExchangeName}",
        ListingErrorKind.Unavailable => $"{Symbol} · {ExchangeName}",
        _ => string.Empty
    };

    #region Factory Methods
    public static ListingErrorViewModel NotFound(string mic, string symbol)
    {
        return new ListingErrorViewModel()
        {
            ExchangeName = ExchangeNames.For(mic.ToUpperInvariant()),
            Kind = ListingErrorKind.NotFound,
            Symbol = symbol
        };
    }
    public static ListingErrorViewModel Unavailable(string mic, string symbol, MarketDataFailureReason reason)
    {
        return new ListingErrorViewModel()
        {
            ExchangeName = ExchangeNames.For(mic.ToUpperInvariant()),
            Kind = ListingErrorKind.Unavailable,
            Symbol = symbol,
            Message = reason switch
            {
                MarketDataFailureReason.RateLimited =>
                    "Stock data is busy right now. Wait a minute and try again.",
                _ => "Stock data is temporarily unavailable because the market-data provider isn't responding. Try again in a minute."
            }
        };
    }
    #endregion
}
public enum ListingErrorKind { NotFound, Unavailable }
