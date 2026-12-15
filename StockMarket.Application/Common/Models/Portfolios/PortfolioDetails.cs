using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Common.Models.Portfolios;

public sealed record PortfolioDetails(
    Guid Id,
    string Name,
    CurrencyCode Currency,
    DateTimeOffset CreatedAtUtc);
