namespace StockMarket.Application.Common.Exceptions;

public sealed class PortfolioNotFoundException : Exception
{
    public Guid PortfolioId { get; }

    public PortfolioNotFoundException(Guid portfolioId)
        : base($"Portfolio '{portfolioId}' was not found.")
    {
        PortfolioId = portfolioId;
    }
}
