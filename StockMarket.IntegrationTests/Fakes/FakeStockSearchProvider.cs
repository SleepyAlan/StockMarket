using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.IntegrationTests.Fakes;

/// <summary>In-memory search provider: returns whatever the test set, or throws <see cref="Failure"/>.</summary>
public sealed class FakeStockSearchProvider : IStockSearchProvider
{
    public IReadOnlyList<StockSearchResult> Results { get; set; } = [];

    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<StockSearchResult>> SearchStocksAsync(
        string searchTerm, CancellationToken cancellationToken = default) =>
        Failure is null
            ? Task.FromResult(Results)
            : Task.FromException<IReadOnlyList<StockSearchResult>>(Failure);
}

/// <summary>
/// In-memory listing catalogue: a symbol is verified only if the test added it.
/// Set <see cref="Failure"/> to make every lookup throw, as if the catalogue couldn't be loaded.
/// Like Finnhub's provider, <see cref="ResolveAsync"/> rejects an exchange outside <see cref="SupportedExchanges.All"/>
/// with <see cref="NotSupportedException"/>, as the port documents, so a caller that skips that check fails here too.
/// </summary>
public sealed class FakeStockListingMetadataProvider : IStockListingMetadataProvider
{
    private readonly Dictionary<TickerSymbol, VerifiedStockListing> _listings = [];

    public Exception? Failure { get; set; }

    /// <param name="name">The catalogue's description, which the details page shows when there's no profile.</param>
    public VerifiedStockListing Add(string symbol, ExchangeCode exchange, string? name = null)
    {
        var ticker = new TickerSymbol(symbol);
        var listing = new VerifiedStockListing(
            new StockReference(ticker, exchange), new CurrencyCode("USD"), ticker.Value, "Fake", name);

        _listings[ticker] = listing;
        return listing;
    }

    public void Clear()
    {
        _listings.Clear();
        Failure = null;
    }

    public Task<VerifiedStockListing?> ResolveAsync(
        StockReference stock, CancellationToken cancellationToken = default)
    {
        if (!SupportedExchanges.IsSupported(stock.Exchange))
        {
            return Task.FromException<VerifiedStockListing?>(
                new NotSupportedException($"Exchange {stock.Exchange} is not supported."));
        }

        if (Failure is not null)
        {
            return Task.FromException<VerifiedStockListing?>(Failure);
        }

        return Task.FromResult<VerifiedStockListing?>(
            _listings.TryGetValue(stock.Symbol, out var listing) && listing.Stock == stock ? listing : null);
    }

    public Task<IReadOnlyList<VerifiedStockListing>> FindBySymbolAsync(
        TickerSymbol symbol, CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<VerifiedStockListing>>(Failure);
        }

        return Task.FromResult<IReadOnlyList<VerifiedStockListing>>(
            _listings.TryGetValue(symbol, out var listing) ? [listing] : []);
    }
}
