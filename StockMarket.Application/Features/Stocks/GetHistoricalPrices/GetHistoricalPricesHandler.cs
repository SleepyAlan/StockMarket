using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;

namespace StockMarket.Application.Features.Stocks.GetHistoricalPrices;

public sealed class GetHistoricalPricesHandler
{
    private readonly IStockListingMetadataProvider _listingProvider;
    private readonly IHistoricalPriceProvider _historicalPriceProvider;

    public GetHistoricalPricesHandler(
        IStockListingMetadataProvider listingProvider,
        IHistoricalPriceProvider historicalPriceProvider)
    {
        _listingProvider = listingProvider;
        _historicalPriceProvider = historicalPriceProvider;
    }

    /// <returns>
    /// The bars in ascending time order, or <c>null</c> when the exchange isn't supported,
    /// the symbol isn't listed on it, or the provider has no data.
    /// </returns>
    /// <exception cref="StockMarket.Application.Common.Exceptions.MarketDataUnavailableException">
    /// The listing couldn't be verified or the prices couldn't be loaded.
    /// </exception>
    public async Task<HistoricalPriceSeries?> HandleAsync(
       GetHistoricalPricesQuery query,
       CancellationToken cancellationToken = default)
    {
        // Validate input
        ArgumentNullException.ThrowIfNull(query, nameof(query));
        ArgumentNullException.ThrowIfNull(query.Stock, nameof(query.Stock));

        if (!Enum.IsDefined(query.Interval))
        {
            throw new ArgumentOutOfRangeException(nameof(query.Interval));
        }

        if (!Enum.IsDefined(query.Adjustment))
        {
            throw new ArgumentOutOfRangeException(nameof(query.Adjustment));
        }

        // Normalize timestamps
        var fromUtc = query.FromUtc.ToUniversalTime();
        var toUtc = query.ToUtc.ToUniversalTime();

        if (fromUtc >= toUtc)
        {
            throw new ArgumentException(
                "The starting date must be before the ending date.");
        }

        if (!SupportedExchanges.IsSupported(query.Stock.Exchange))
        {
            return null;
        }

        // The provider needs the listing's currency, which only a verified listing carries.
        var listing = await _listingProvider.ResolveAsync(query.Stock, cancellationToken);
        if (listing is null)
        {
            return null;
        }

        // Providers get their own request type, always with UTC timestamps.
        var request = new HistoricalPriceRequest(
            listing,
            fromUtc,
            toUtc,
            query.Interval,
            query.Adjustment);

        var result = await _historicalPriceProvider
            .GetHistoricalPricesAsync(request, cancellationToken);

        if (result is null) return null;

        // Normalize ordering for the charting layer.
        return result with
        {
            Bars = result.Bars
                .OrderBy(x => x.TimestampUtc)
                .ToArray()
        };
    }
}
