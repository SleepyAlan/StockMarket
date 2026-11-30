using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Web.Models.Stocks;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Mapping;

public static class StockSearchMapper
{
    /// <summary>Most rows the page shows; past this, the heading says how many were left out.</summary>
    public const int MaxResults = 25;

    public static StockSearchViewModel ToViewModel(string query, IReadOnlyList<StockSearchResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        // Only verified listings get a row: they're the only ones a details link can safely point to.
        var verified = results.Where(r => r.IsVerified).ToList();

        return new StockSearchViewModel
        {
            Status = verified.Count > 0 ? StockSearchStatus.Results : StockSearchStatus.NoResults,
            Query = query,
            Results = verified.Take(MaxResults).Select(ToItem).ToList(),
            TotalCount = verified.Count,
            UnsupportedCount = results.Count - verified.Count
        };
    }

    private static StockSearchItemViewModel ToItem(StockSearchResult result)
    {
        // only called for verified results, which always have one.
        // If null here, the search provider is broken and we should fix it.
        ArgumentNullException.ThrowIfNull(result.Exchange);
        var exchange = result.Exchange;

        return new StockSearchItemViewModel
        {
            Symbol = result.Symbol.Value,
            CompanyName = result.CompanyName,
            Mic = exchange.Value,
            ExchangeName = ExchangeNames.For(exchange),
            SecurityType = result.SecurityType
        };
    }
}
