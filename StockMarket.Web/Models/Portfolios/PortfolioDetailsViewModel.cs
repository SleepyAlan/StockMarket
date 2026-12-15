namespace StockMarket.Web.Models.Portfolios;

public sealed class PortfolioDetailsViewModel
{
    public required string Name { get; init; }
    public required string CreatedOn { get; init; }
    public required string Currency { get; init; }
}
