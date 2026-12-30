using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Common.Models.Portfolios;

/// <summary>
/// One portfolio as its own page shows it: its id, its name, the currency its amounts are in, and when it was
/// created.
/// </summary>
/// <remarks>Built only for the user's own portfolio, so it carries no owner id.</remarks>
public sealed record PortfolioDetails(
    Guid Id,
    string Name,
    CurrencyCode Currency,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<PortfolioTransactionSummary> Transactions);
