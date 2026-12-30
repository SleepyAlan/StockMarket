using StockMarket.Domain.Entities;

namespace StockMarket.Application.Common.Models.Portfolios;

/// <summary>
/// One transaction as its portfolio's page lists it: the New York date the user gave, the type, and the amount, which
/// is positive and in the portfolio's currency (<see cref="PortfolioDetails.Currency"/>).
/// </summary>
public sealed record PortfolioTransactionSummary(
    DateOnly Date,
    PortfolioTransactionType Type,
    decimal Amount);
