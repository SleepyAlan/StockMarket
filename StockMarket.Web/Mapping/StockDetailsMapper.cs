using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Features.Stocks.GetStockDetails;
using StockMarket.Web.Models.Stocks;
using StockMarket.Web.Presentation;
using System.Globalization;
using System.Text.RegularExpressions;

namespace StockMarket.Web.Mapping;

public static class StockDetailsMapper
{
    public static StockDetailsViewModel ToViewModel(StockDetailsResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new StockDetailsViewModel()
        {
            Header = ToHeader(result),
            About = ToAbout(result),
            QuoteStatus = result.Quote.Status,
            Quote = result.Quote.Status == MarketDataStatus.Loaded ? ToQuote(result) : null
        };
    }

    private static StockAboutViewModel ToAbout(StockDetailsResult result)
    {
        //About rows: Rows come in this order, and each is skipped when it has no value:
        //Industry.
        //Country, as the RegionInfo English name(US → United States), or the raw value if RegionInfo rejects it.
        //Listed since, formatted with MarketFormat.Date.
        //Website, shown as the host without a leading www., with Url set to the full URL.
        //Always last: Exchange(Nasdaq(XNAS)) and Currency(USD). If the profile is missing or failed, only these two rows appear.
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
                var displayUrl = Regex.Replace(
                    url.Trim(),
                    @"^(?:https?://)?(?:www\.)?|/.*$",
                    "",
                    RegexOptions.IgnoreCase
                ).ToLowerInvariant();

                rows.Add(new("Website", displayUrl, url));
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

    private static StockHeaderViewModel ToHeader(StockDetailsResult result)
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
            LogoUrl = result.Profile.IsLoaded ? result.Profile.Value.LogoUrl : null
        };
    }
}
