using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;

namespace StockMarket.Application.Features.Stocks.GetStockDetails;

/// <summary>
/// Represents stock details composed of a verified listing, company profile data, and current quote data.
/// </summary>
/// <param name="Listing">Verified stock listing information.</param>
/// <param name="Profile">Company profile market data result.</param>
/// <param name="Quote">Stock quote market data result.</param>
public sealed record StockDetailsResult(
    VerifiedStockListing Listing,
    MarketDataResult<CompanyProfileResult> Profile,
    MarketDataResult<StockQuote> Quote);
