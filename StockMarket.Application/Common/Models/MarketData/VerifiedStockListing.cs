using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Common.Models.MarketData;

/// <summary>
/// A listing a provider has confirmed exists on a supported exchange, with its trading currency.
/// Produced by <see cref="StockMarket.Application.Abstractions.StockMarketData.IStockListingMetadataProvider"/>.
/// While that catalogue can't be reached, the stock page uses the copy the app stored when someone first added the
/// listing instead; its <see cref="Provider"/> is then <see cref="AppCatalogue"/>.
/// Search uses it to mark hits as verified, registration checks it before saving anything, and the
/// quote and price-history providers take it so they know which currency the prices are in.
/// </summary>
/// <param name="Name">
/// The provider's own name for the security ("APPLE INC"), when it has one. The details page falls
/// back to it when there's no company profile, which is the usual case for ETFs.
/// </param>
public sealed record VerifiedStockListing(
    StockReference Stock,
    CurrencyCode Currency,
    string ProviderSymbol,
    string Provider,
    string? Name = null)
{
    public const string AppCatalogue = "StockMarket";
}