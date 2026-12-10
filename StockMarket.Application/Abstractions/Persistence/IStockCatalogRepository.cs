using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.Entities;

namespace StockMarket.Application.Abstractions.Persistence;

/// <summary>
/// The app's own record of the listings users have added and their companies, shared by every user. Registration is
/// the only writer, and its adds are saved by <see cref="IUnitOfWork"/>.
/// </summary>
public interface IStockCatalogRepository
{
    Task<Guid?> GetListingIdAsync(
        StockReference stock, CancellationToken cancellationToken = default);

    Task AddCompanyAsync(
        Company company, CancellationToken cancellationToken = default);

    Task AddStockListingAsync(
        StockListing listing, CancellationToken cancellationToken = default);

    /// <summary>
    /// The listing stored for this exchange and symbol, as a <see cref="VerifiedStockListing"/> with the company's name
    /// and <see cref="VerifiedStockListing.AppCatalogue"/> as its provider, or null when nobody has added it. The stock
    /// page falls back to it when the catalogue can't be reached.
    /// </summary>
    Task<VerifiedStockListing?> GetStoredListingAsync(
        StockReference stock, CancellationToken cancellationToken = default);
}
