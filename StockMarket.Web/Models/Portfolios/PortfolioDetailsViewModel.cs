namespace StockMarket.Web.Models.Portfolios;

/// <summary>
/// Everything a portfolio's page renders, ready to show: the name, the New York date it was created
/// ("Dec 14, 2026") and its currency code ("USD").
/// </summary>
public sealed class PortfolioDetailsViewModel
{
    public required string Name { get; init; }
    public required string CreatedOn { get; init; }
    public required string Currency { get; init; }
}
