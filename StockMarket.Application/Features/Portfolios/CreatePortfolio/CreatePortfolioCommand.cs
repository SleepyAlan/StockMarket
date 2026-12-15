namespace StockMarket.Application.Features.Portfolios.CreatePortfolio;

/// <summary>Asks to create a portfolio for the signed-in user.</summary>
/// <remarks>Only the name, as typed: the owner and the currency are the handler's to decide.</remarks>
public sealed record CreatePortfolioCommand(string Name);
