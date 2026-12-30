namespace StockMarket.Application.Common.Exceptions;

/// <summary>
/// The signed-in user has no portfolio with this id: it doesn't exist, or it belongs to someone else. Thrown by
/// handlers that change an existing portfolio, such as <c>RecordDepositHandler</c>, before anything changes; the
/// deposit page answers 404.
/// </summary>
/// <remarks>
/// One type and one message for both cases on purpose, so nothing downstream can tell them apart and confirm that
/// someone else's id exists. Reads answer the same way with null instead (<c>GetPortfolioDetailsHandler</c>).
/// </remarks>
public sealed class PortfolioNotFoundException : Exception
{
    public Guid PortfolioId { get; }

    public PortfolioNotFoundException(Guid portfolioId)
        : base($"Portfolio '{portfolioId}' was not found.")
    {
        PortfolioId = portfolioId;
    }
}
