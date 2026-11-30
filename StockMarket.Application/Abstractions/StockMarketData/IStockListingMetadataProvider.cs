using StockMarket.Application.Common.Models;
using StockMarket.Application.Features.Stocks.ResolveOrRegisterStockListing;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Abstractions.StockMarketData;

/// <summary>
/// Read-only access to a provider's catalogue of listed securities. Never writes to the database.
/// Implementations throw <see cref="StockMarket.Application.Common.Exceptions.MarketDataUnavailableException"/>
/// when the provider can't be reached.
/// </summary>
public interface IStockListingMetadataProvider
{
    /// <summary>Verifies one exchange-and-symbol pair.</summary>
    /// <returns>The verified listing, or <see langword="null"/> if the symbol isn't listed on that exchange.</returns>
    /// <exception cref="NotSupportedException">The exchange isn't one of <see cref="SupportedExchanges.All"/>.</exception>
    Task<VerifiedStockListing?> ResolveAsync(
        StockReference stock, CancellationToken cancellationToken = default);

    /// <summary>Finds where a symbol is listed across <see cref="SupportedExchanges.All"/>.</summary>
    /// <returns>Usually zero or one listing, since a US ticker belongs to a single exchange.</returns>
    Task<IReadOnlyList<VerifiedStockListing>> FindBySymbolAsync(
        TickerSymbol symbol, CancellationToken cancellationToken = default);
}
