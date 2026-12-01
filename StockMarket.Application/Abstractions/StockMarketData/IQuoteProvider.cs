using StockMarket.Application.Common.Models.MarketData;

namespace StockMarket.Application.Abstractions.StockMarketData;

public interface IQuoteProvider
{
    /// <summary>Gets the latest quote for a listing that has already been verified.</summary>
    /// <param name="listing">The verified listing. Its <see cref="VerifiedStockListing.Currency"/> is the quote's currency.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>The quote, or <c>null</c> when the provider has no usable price for the listing.</returns>
    /// <exception cref="StockMarket.Application.Common.Exceptions.MarketDataUnavailableException">
    /// The provider couldn't be reached, rate limited the request, or rejected the credentials.
    /// </exception>
    Task<StockQuote?> GetStockQuoteAsync(
        VerifiedStockListing listing, CancellationToken cancellationToken = default);
}