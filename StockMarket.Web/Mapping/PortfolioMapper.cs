using StockMarket.Application.Common.Models.Portfolios;
using StockMarket.Web.Models.Portfolios;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Mapping;

public static class PortfolioMapper
{
    public static PortfolioIndexViewModel ToIndexViewModel(
        IReadOnlyList<PortfolioSummary> portfolios, CreatePortfolioInput newPortfolio)
    {
        ArgumentNullException.ThrowIfNull(portfolios);
        ArgumentNullException.ThrowIfNull(newPortfolio);

        return new PortfolioIndexViewModel
        {
            Portfolios = portfolios.Select(p => new PortfolioSummaryViewModel
            {
                Name = p.Name,
                CreatedOn = MarketFormat.EasternDate(p.CreatedAtUtc)
            }).ToList(),
            NewPortfolio = newPortfolio
        };
    }
}
