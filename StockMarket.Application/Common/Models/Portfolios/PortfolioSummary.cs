namespace StockMarket.Application.Common.Models.Portfolios;

/// <summary>One portfolio as the portfolios page lists it: its id, its name and when it was created.</summary>
/// <remarks>Built only for the user's own portfolios, so it carries no owner id.</remarks>
public sealed record PortfolioSummary(Guid Id, string Name, DateTimeOffset CreatedAtUtc);
