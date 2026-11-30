using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Features.Stocks.SearchStocks;

public sealed class SearchStocksHandler
{
    public const int MaxSearchTermLength = 255;

    private readonly IStockSearchProvider _stockSearchProvider;
    private readonly IStockListingMetadataProvider _listingMetadataProvider;

    public SearchStocksHandler(
        IStockSearchProvider stockSearchProvider,
        IStockListingMetadataProvider listingMetadataProvider)
    {
        _stockSearchProvider = stockSearchProvider;
        _listingMetadataProvider = listingMetadataProvider;
    }

    /// <summary>Searches the provider, then checks every hit against the listing catalogue.</summary>
    /// <returns>
    /// Hits in provider order, with exact ticker matches first. Hits listed on a supported exchange
    /// carry a verified <see cref="StockSearchResult.Exchange"/> and <see cref="StockSearchResult.Currency"/>;
    /// the rest have both set to null and must not be treated as listings.
    /// </returns>
    /// <exception cref="StockMarket.Application.Common.Exceptions.MarketDataUnavailableException">
    /// Search or verification couldn't reach the provider.
    /// </exception>
    public async Task<IReadOnlyList<StockSearchResult>> HandleAsync(
        SearchStocksQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query, nameof(query));

        string searchTerm = query.SearchTerm?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            throw new ArgumentException("Search term cannot be null or empty.");
        }
        if (searchTerm.Length > MaxSearchTermLength)
        {
            throw new ArgumentException($"Search term cannot exceed {MaxSearchTermLength} characters.");
        }

        var hits = await _stockSearchProvider
            .SearchStocksAsync(searchTerm, cancellationToken);

        var results = new List<StockSearchResult>(hits.Count);
        var seen = new HashSet<TickerSymbol>();

        foreach (var hit in hits)
        {
            if (!seen.Add(hit.Symbol))
            {
                continue; // providers sometimes repeat a symbol; verify it once
            }

            var listings = await _listingMetadataProvider
                .FindBySymbolAsync(hit.Symbol, cancellationToken);

            // Exchange cannot be verified.
            if (listings.Count == 0)
            {
                
                results.Add(hit with { Exchange = null, Currency = null });
                continue;
            }

            // Exchange verified; add one result per listing.
            foreach (var listing in listings)
            {
                results.Add(hit with 
                {
                    Exchange = listing.Stock.Exchange,
                    Currency = listing.Currency
                });
            }
        }

        return results
            .OrderByDescending(r => 
                string.Equals(r.Symbol.Value, searchTerm,
                StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
