namespace StockMarket.Application.Features.Portfolios.GetPortfolios;

/// <summary>Asks for the signed-in user's portfolios.</summary>
/// <remarks>Empty on purpose: whose portfolios they are comes from the handler, never from the request.</remarks>
public sealed record GetPortfoliosQuery();
