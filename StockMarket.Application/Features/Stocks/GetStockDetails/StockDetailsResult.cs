using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;

namespace StockMarket.Application.Features.Stocks.GetStockDetails;

/// <summary>
/// Represents stock details composed of a verified listing, company profile data, and current quote data.
/// </summary>
/// <param name="Listing">
/// The listing the catalogue verified, or the app's stored copy when the catalogue couldn't be reached.
/// </param>
/// <param name="Profile">Company profile market data result.</param>
/// <param name="Quote">Stock quote market data result.</param>
/// <param name="CatalogueError">
/// Why the catalogue couldn't be reached when <paramref name="Listing"/> is the stored copy, so the caller can log it;
/// otherwise null.
/// </param>
public sealed record StockDetailsResult(
    VerifiedStockListing Listing,
    MarketDataResult<CompanyProfileResult> Profile,
    MarketDataResult<StockQuote> Quote,
    MarketDataUnavailableException? CatalogueError);
