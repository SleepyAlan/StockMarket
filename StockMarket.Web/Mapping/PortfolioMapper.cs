using StockMarket.Application.Common.Models.Portfolios;
using StockMarket.Web.Models.Portfolios;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Mapping;

/// <summary>Turns portfolio read models into the view models the portfolio pages render.</summary>
public static class PortfolioMapper
{
    /// <summary>
    /// The list page's model. Keeps the portfolios in the order given (the query sorts them), shows each creation
    /// date as a New York date like every other date in the app, and carries the form's input through, so a failed
    /// create shows what was typed.
    /// </summary>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static PortfolioIndexViewModel ToIndexViewModel(
        IReadOnlyList<PortfolioSummary> portfolios, CreatePortfolioInput newPortfolio)
    {
        ArgumentNullException.ThrowIfNull(portfolios);
        ArgumentNullException.ThrowIfNull(newPortfolio);

        return new PortfolioIndexViewModel
        {
            Portfolios = portfolios.Select(p => new PortfolioSummaryViewModel
            {
                Id = p.Id,
                Name = p.Name,
                CreatedOn = MarketFormat.EasternDate(p.CreatedAtUtc)
            }).ToList(),
            NewPortfolio = newPortfolio
        };
    }

    /// <summary>
    /// A portfolio page's model: the creation date as a New York date, like every other date in the app, and the
    /// currency as its code.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="details"/> is null.</exception>
    public static PortfolioDetailsViewModel ToDetailsViewModel(PortfolioDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        return new PortfolioDetailsViewModel
        {
            Name = details.Name,
            CreatedOn = MarketFormat.EasternDate(details.CreatedAtUtc),
            Currency = details.Currency.Value
        };
    }
}
