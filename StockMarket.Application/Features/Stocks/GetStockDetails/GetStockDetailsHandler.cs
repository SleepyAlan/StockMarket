using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;

namespace StockMarket.Application.Features.Stocks.GetStockDetails;

/// <summary>
/// Gathers a listing's page: the listing itself, its company profile and its latest quote. A failed profile or quote
/// becomes a failed section, and a stock someone has added still has a page while the catalogue can't be reached.
/// </summary>
public sealed class GetStockDetailsHandler
{
    private readonly IStockListingMetadataProvider _listingProvider;
    private readonly IStockCatalogRepository _catalogRepository;
    private readonly ICompanyProfileProvider _companyProfileProvider;
    private readonly IQuoteProvider _quoteProvider;

    public GetStockDetailsHandler(
        IStockListingMetadataProvider listingProvider,
        IStockCatalogRepository catalogRepository,
        ICompanyProfileProvider companyProfileProvider,
        IQuoteProvider quoteProvider)
    {
        _listingProvider = listingProvider;
        _catalogRepository = catalogRepository;
        _companyProfileProvider = companyProfileProvider;
        _quoteProvider = quoteProvider;
    }

    /// <summary>
    /// Checks the listing against the catalogue, then loads its profile and quote together.
    /// </summary>
    /// <remarks>
    /// When the catalogue can't be reached, the copy the app stored when someone first added the stock stands in, and
    /// the catalogue's failure comes back in <see cref="StockDetailsResult.CatalogueError"/> for the caller to log.
    /// A catalogue that answers is never second-guessed: a listing it doesn't have is not found, even if a copy is
    /// stored.
    /// </remarks>
    /// <returns>
    /// The details, or <c>null</c> when the exchange isn't supported or the symbol isn't listed on it.
    /// </returns>
    /// <exception cref="MarketDataUnavailableException">
    /// The catalogue couldn't be reached and nobody has added the stock. Profile and quote failures
    /// don't throw: they come back as <see cref="MarketDataStatus.Failed"/> so the rest of the page still shows.
    /// </exception>
    public async Task<StockDetailsResult?> HandleAsync(
        GetStockDetailsQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query, nameof(query));
        ArgumentNullException.ThrowIfNull(query.Stock, nameof(query.Stock));

        // Unsupported exchange is "not found"
        if (!SupportedExchanges.IsSupported(query.Stock.Exchange))
        {
            return null;
        }

        // Retrieve from provider. If MarketDataUnavailableException thrown, fallback to catalog, else null.
        VerifiedStockListing? listing;
        MarketDataUnavailableException? catalogueError = null;
        try
        {
            listing = await _listingProvider.ResolveAsync(query.Stock, cancellationToken);
            if (listing is null)
            {
                return null;
            }
        }
        catch (MarketDataUnavailableException ex)
        {
            listing = await _catalogRepository
                .GetStoredListingAsync(query.Stock, cancellationToken);
            if (listing is null)
            {
                throw;
            }
            catalogueError = ex;
        }

        // Independent lookups, run together.
        var profileTask = LoadAsync<CompanyProfileResult>(
            () => _companyProfileProvider.GetCompanyProfileAsync(listing.Stock, cancellationToken));

        var quoteTask = LoadAsync<StockQuote>(
            () => _quoteProvider.GetStockQuoteAsync(listing, cancellationToken));

        await Task.WhenAll(profileTask, quoteTask);

        return new StockDetailsResult(listing, await profileTask, await quoteTask, catalogueError);
    }

    // Only provider failures become a result. Anything else (a bug, the caller cancelling) still throws.
    private static async Task<MarketDataResult<T>> LoadAsync<T>(Func<Task<T?>> load) where T : class
    {
        try
        {
            var value = await load();
            return value is null ? MarketDataResult<T>.Missing() : MarketDataResult<T>.Loaded(value);
        }
        catch (MarketDataUnavailableException ex)
        {
            return MarketDataResult<T>.Failed(ex);
        }
    }
}