using StockMarket.Application.Common.Models.MarketData;

namespace StockMarket.Web.Models.Stocks;

public sealed class StockAboutViewModel
{
    public required MarketDataStatus ProfileStatus { get; init; }
    public required IReadOnlyList<AboutRowViewModel> Rows { get; init; }
    public string? Note => ProfileStatus switch
    {
        MarketDataStatus.Missing => "No company profile for this listing. Funds and ETFs usually don't have one.",
        MarketDataStatus.Failed => "Company details aren't available right now.",
        _ => null,

    };
}
public sealed record AboutRowViewModel(string Label, string Value, string? Url = null);
