namespace StockMarket.Web.Models.Portfolios;

/// <summary>
/// Everything /portfolios renders: the user's portfolios, A to Z, and the create form's input (empty on a visit,
/// as posted after a failed create).
/// </summary>
public sealed class PortfolioIndexViewModel
{
    public required IReadOnlyList<PortfolioSummaryViewModel> Portfolios { get; init; }
    public required CreatePortfolioInput NewPortfolio { get; init; }
}
