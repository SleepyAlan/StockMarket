using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Application.Features.Stocks.GetStockDetails;
using StockMarket.Web.Models.Stocks;
using StockMarket.Web.Presentation;
using System.Globalization;

namespace StockMarket.Web.Mapping;

/// <summary>
/// Turns a stock's details, and the signed-in user's watchlists when there are any, into the model the stock page
/// renders.
/// </summary>
public static class StockDetailsMapper
{
    /// <summary>The stock page's model: the header, the quote (or why there isn't one) and the About rows.</summary>
    /// <param name="result">The listing with its profile and quote, each loaded, missing or failed.</param>
    /// <param name="watchlists">
    /// The signed-in user's watchlists for the header's Add menu, kept in the order given; null when nobody is signed
    /// in. Null and empty stay apart: the header offers to log in for one and to create a watchlist for the other.
    /// </param>
    public static StockDetailsViewModel ToViewModel(
        StockDetailsResult result,
        IReadOnlyList<WatchlistMembership>? watchlists)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StockDetailsViewModel()
        {
            Header = ToHeader(result, watchlists),
            About = ToAbout(result),
            QuoteStatus = result.Quote.Status,
            Quote = ToQuote(result)
        };
    }

    private static StockAboutViewModel ToAbout(StockDetailsResult result)
    {
        var rows = new List<AboutRowViewModel>();
        if (result.Profile.IsLoaded)
        {
            if (result.Profile.Value.Industry is string industry)
            {
                rows.Add(new("Industry", industry));
            }
            if (result.Profile.Value.CountryCode is string code)
            {
                try
                {
                    var region = new RegionInfo(code);
                    rows.Add(new("Country", region.EnglishName));
                }
                catch (ArgumentException)
                {
                    rows.Add(new("Country", code));
                }
            }
            if (result.Profile.Value.IpoDate is DateOnly listedDate)
            {
                string formattedDate = MarketFormat.Date(listedDate);
                rows.Add(new("Listed since", formattedDate));
            }
            if (result.Profile.Value.WebsiteUrl is string url)
            {
                rows.Add(new("Website", FormatDisplayHost(url), url));
            }
        }
        var exchange = result.Listing.Stock.Exchange.Value;
        rows.Add(new("Exchange", $"{ExchangeNames.For(exchange)} ({exchange})"));
        var currency = result.Listing.Currency.Value;
        rows.Add(new("Currency", currency));
        

        return new StockAboutViewModel()
        {
            ProfileStatus = result.Profile.Status,
            Rows = rows
        };
    }

    private static StockQuoteViewModel? ToQuote(StockDetailsResult result)
    {
        if (!result.Quote.IsLoaded) return null;

        return new StockQuoteViewModel()
        {
            AsOfText = MarketFormat.EasternTime(result.Quote.Value.AtThisTimeUtc),
            Currency = result.Listing.Currency.Value,
            PriceText = MarketFormat.Price(result.Quote.Value.Price),
            Provider = result.Quote.Value.Provider,
            Change = result.Quote.Value.PreviousClose?.Amount is > 0 ?
                MarketFormat.Change(result.Quote.Value.Price, result.Quote.Value.PreviousClose) :
                null
        };
    }

    private static StockHeaderViewModel ToHeader(
        StockDetailsResult result,
        IReadOnlyList<WatchlistMembership>? watchlists)
    {
        return new StockHeaderViewModel()
        {
            Currency = result.Listing.Currency.Value,
            DisplayName =
                result.Profile.IsLoaded && !string.IsNullOrWhiteSpace(result.Profile.Value.Name)
                ? result.Profile.Value.Name
                : !string.IsNullOrWhiteSpace(result.Listing.Name)
                ? result.Listing.Name
                : result.Listing.Stock.Symbol.Value,
            ExchangeName = ExchangeNames.For(result.Listing.Stock.Exchange.Value),
            Mic = result.Listing.Stock.Exchange.Value,
            Symbol = result.Listing.Stock.Symbol.Value,
            LogoUrl = result.Profile.IsLoaded ? result.Profile.Value.LogoUrl : null,
            Watchlists = watchlists?.Select(w => new WatchlistOptionViewModel()
            {
                Id = w.Id,
                Name = w.Name,
                ContainsStock = w.ContainsStock
            }).ToList()
        };
    }

    private static string FormatDisplayHost(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return url;

        var host = uri.Host;

        if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
        {
            host = host[4..];
        }

        return host;
    }

}
