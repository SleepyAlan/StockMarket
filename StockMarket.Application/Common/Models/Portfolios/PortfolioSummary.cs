namespace StockMarket.Application.Common.Models.Portfolios;

public sealed record PortfolioSummary(Guid Id, string Name, DateTimeOffset CreatedAtUtc);
