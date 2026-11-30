using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Features.Stocks.ResolveOrRegisterStockListing;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Infrastructure.StockMarketData.Finnhub.Providers;

public sealed class FinnhubStockListingMetadataProvider : IStockListingMetadataProvider
{
    private readonly FinnhubSymbolCatalog _catalog;

    public FinnhubStockListingMetadataProvider(FinnhubSymbolCatalog catalog)
    {
        _catalog = catalog;
    }

    public async Task<VerifiedStockListing?> ResolveAsync(
        StockReference stock, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stock);

        if (!SupportedExchanges.IsSupported(stock.Exchange))
        {
            throw new NotSupportedException($"Exchange {stock.Exchange} is not supported.");
        }

        return await _catalog.FindAsync(stock.Exchange, stock.Symbol, cancellationToken);
    }

    public async Task<IReadOnlyList<VerifiedStockListing>> FindBySymbolAsync(
        TickerSymbol symbol, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(symbol);

        // In parallel: on a cold cache that's one round trip for all the exchange lists instead of five.
        var lookups = SupportedExchanges.All
            .Select(exchange => _catalog.FindAsync(exchange, symbol, cancellationToken));

        var listings = await Task.WhenAll(lookups);

        return listings.OfType<VerifiedStockListing>().ToList();
    }
}