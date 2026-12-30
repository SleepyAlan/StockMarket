using StockMarket.Domain.Entities;

namespace StockMarket.Application.Common.Models.Portfolios;

public sealed record PortfolioTransactionSummary(
    DateOnly Date,
    PortfolioTransactionType Type,
    decimal Amount);
