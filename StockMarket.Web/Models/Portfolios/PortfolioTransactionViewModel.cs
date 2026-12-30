namespace StockMarket.Web.Models.Portfolios;

/// <summary>
/// One row of a portfolio's transactions table, as text ready to print: the date ("Dec 29, 2026"), the type
/// ("Deposit") and the amount ("$1,500.00").
/// </summary>
public sealed class PortfolioTransactionViewModel
{
    public required string Date { get; init; }
    public required string Type { get; init; }
    public required string Amount { get; init; }
}
