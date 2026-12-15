namespace StockMarket.Web.Models.Portfolios;

/// <summary>
/// One row on /portfolios, a link to the portfolio's page: the id for that link, the name, and the New York date
/// it was created, such as "Dec 10, 2026".
/// </summary>
public sealed class PortfolioSummaryViewModel
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string CreatedOn { get; init; }
}
