namespace StockMarket.Web.Models.Portfolios;

public sealed class PortfolioIndexViewModel
{
    public required IReadOnlyList<PortfolioSummaryViewModel> Portfolios { get; set; }
    public required CreatePortfolioInput NewPortfolio { get; set; }
}
