namespace StockMarket.Web.Models.Portfolios;

public sealed class PortfolioIndexViewModel
{
    public required IReadOnlyList<PortfolioSummaryViewModel> Portfolios { get; init; }
    public required CreatePortfolioInput NewPortfolio { get; init; }
}
