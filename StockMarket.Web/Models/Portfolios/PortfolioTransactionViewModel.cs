namespace StockMarket.Web.Models.Portfolios;

public sealed class PortfolioTransactionViewModel
{
    public required string Date { get; init; }
    public required string Type { get; init; }
    public required string Amount { get; init; }
}
