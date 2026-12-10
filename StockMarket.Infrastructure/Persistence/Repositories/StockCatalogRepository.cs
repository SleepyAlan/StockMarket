using Microsoft.EntityFrameworkCore;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.Entities;

namespace StockMarket.Infrastructure.Persistence.Repositories;

public sealed class StockCatalogRepository : IStockCatalogRepository
{
    private readonly ApplicationDbContext _db;

    public StockCatalogRepository(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task AddCompanyAsync(
        Company company, CancellationToken cancellationToken = default)
    {
        await _db.Companies.AddAsync(company, cancellationToken);
    }

    public async Task AddStockListingAsync(
        StockListing listing, CancellationToken cancellationToken = default)
    {
        await _db.StockListings.AddAsync(listing, cancellationToken);
    }

    public async Task<Guid?> GetListingIdAsync(
        StockReference stock, CancellationToken cancellationToken = default)
    {
        return await _db.StockListings
            .AsNoTracking()
            .Where(x => x.Exchange == stock.Exchange && x.Symbol == stock.Symbol)
            .Select(x => (Guid?)x.StockListingId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The stock and provider symbol are taken from <paramref name="stock"/>, which the filter guarantees matches the
    /// stored row, so SQL Server returns only the currency and the company's name.
    /// </remarks>
    public async Task<VerifiedStockListing?> GetStoredListingAsync(
        StockReference stock, CancellationToken cancellationToken = default)
    {
        return await (
            from listing in _db.StockListings.AsNoTracking()
            join company in _db.Companies.AsNoTracking()
                on listing.CompanyId equals company.CompanyId
            where listing.Exchange == stock.Exchange && listing.Symbol == stock.Symbol
            select new VerifiedStockListing(
                Stock: stock,
                Currency: listing.Currency,
                ProviderSymbol: stock.Symbol.Value,
                Provider: VerifiedStockListing.AppCatalogue,
                Name: company.Name))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
