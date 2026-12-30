namespace StockMarket.Web.Models.Portfolios;

/// <summary>
/// Everything a portfolio's page renders, ready to show: the name, the New York date it was created
/// ("Dec 14, 2026"), its currency code ("USD") and its id, for the link to the deposit form.
/// </summary>
public sealed class PortfolioDetailsViewModel
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string CreatedOn { get; init; }
    public required string Currency { get; init; }
    public required IReadOnlyList<PortfolioTransactionViewModel> Transactions { get; init; }
}
