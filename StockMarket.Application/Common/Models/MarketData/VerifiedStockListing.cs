using StockMarket.Domain.ValueObjects;
namespace StockMarket.Application.Common.Models.MarketData;

/// <summary>
/// A listing a provider has confirmed exists on a supported exchange, with its trading currency.
/// Produced by <see cref="StockMarket.Application.Abstractions.StockMarketData.IStockListingMetadataProvider"/>;
/// search uses it to mark hits as verified, and registration checks it before saving anything.
/// </summary>
public sealed record VerifiedStockListing(
    StockReference Stock,
    CurrencyCode Currency,
    string ProviderSymbol,
    string Provider);
