namespace StockMarket.Application.Features.Portfolios.GetPortfolioDetails;

/// <summary>Asks for one of the signed-in user's portfolios.</summary>
/// <param name="PortfolioId">
/// Which portfolio, from the URL. There's deliberately no user id here: whose portfolio it must be comes from
/// <see cref="GetPortfolioDetailsHandler"/>, never from the request.
/// </param>
public sealed record GetPortfolioDetailsQuery(Guid PortfolioId);
