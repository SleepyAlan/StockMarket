namespace StockMarket.Web.Models.Stocks;

public sealed class StockSearchItemViewModel
{
    public required string Symbol { get; init; }

    public required string CompanyName { get; init; }

    // Goes into the details URL (/stocks/{mic}/{symbol}).
    public required string Mic { get; init; }

    public required string ExchangeName { get; init; }

    // The provider's label ("Common Stock", "ETP", "ADR")
    public string? SecurityType { get; init; }
}
