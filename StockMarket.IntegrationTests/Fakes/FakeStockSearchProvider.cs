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

/// <summary>In-memory listing catalogue: a symbol is verified only if the test added it.</summary>
public sealed class FakeStockListingMetadataProvider : IStockListingMetadataProvider
{
    private readonly Dictionary<TickerSymbol, VerifiedStockListing> _listings = [];

    public void Add(string symbol, ExchangeCode exchange)
    {
        var ticker = new TickerSymbol(symbol);
        _listings[ticker] = new VerifiedStockListing(
            new StockReference(ticker, exchange), new CurrencyCode("USD"), ticker.Value, "Fake");
    }

    public void Clear() => _listings.Clear();

    public Task<VerifiedStockListing?> ResolveAsync(
        StockReference stock, CancellationToken cancellationToken = default) =>
        Task.FromResult<VerifiedStockListing?>(
            _listings.TryGetValue(stock.Symbol, out var listing) && listing.Stock == stock ? listing : null);

    public Task<IReadOnlyList<VerifiedStockListing>> FindBySymbolAsync(
        TickerSymbol symbol, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VerifiedStockListing>>(
            _listings.TryGetValue(symbol, out var listing) ? [listing] : []);
}
