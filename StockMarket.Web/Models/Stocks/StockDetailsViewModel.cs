using StockMarket.Application.Common.Models.MarketData;

namespace StockMarket.Web.Models.Stocks;

public sealed class StockDetailsViewModel
{
    public required StockHeaderViewModel Header { get; init; }
    public required MarketDataStatus QuoteStatus { get; init; }
    public StockQuoteViewModel? Quote { get; init; }
    public required StockAboutViewModel About { get; init; }
    public string? QuoteMessage => QuoteStatus switch
    {
        MarketDataStatus.Missing => "No recent price is available for this listing.",
        MarketDataStatus.Failed => "The latest price isn't available right now. Try again in a minute.",
        _ => null
    };
}
