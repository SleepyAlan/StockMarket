using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Features.Stocks.SearchStocks;

/// <summary>A search hit.</summary>
/// <param name="Exchange">
/// Set only when the listing was verified on a supported exchange. Null means "not verified",
/// never "unknown but probably fine".
/// </param>
/// <param name="Currency">The verified trading currency; null whenever <paramref name="Exchange"/> is null.</param>
/// <param name="SecurityType">The provider's label, such as "Common Stock" or "ETP". For display only.</param>
public sealed record StockSearchResult(
    TickerSymbol Symbol,
    string CompanyName,
    ExchangeCode? Exchange,
    CurrencyCode? Currency,
    string? SecurityType = null)
{
    public bool IsVerified => Exchange is not null && Currency is not null;
}