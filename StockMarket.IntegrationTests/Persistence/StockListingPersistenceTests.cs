using Microsoft.EntityFrameworkCore;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.Persistence.Repositories;
using StockMarket.IntegrationTests.Fixtures;

namespace StockMarket.IntegrationTests.Persistence;

public class StockListingPersistenceTests :
    IClassFixture<SqlServerFixture>,
    IAsyncLifetime
{
    private readonly SqlServerFixture _fixture;

    public StockListingPersistenceTests(SqlServerFixture fixture)
    {
        _fixture = fixture;
    }

    // Runs before each test in this class.
    public async Task InitializeAsync()
    {
        await using var db = _fixture.CreateDbContext();

        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    #region Database Constraint Tests

    [Fact]
    public async Task StockListing_WhenSymbolAndExchangeDuplicate_ThrowsDbUpdateException()
    {
        // Arrange
        await using var db = _fixture.CreateDbContext();

        var company = new Company("Microsoft Corporation", "US");

        db.Companies.Add(company);

        var first = new StockListing(
            company.CompanyId,
            new TickerSymbol("MSFT"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        db.StockListings.Add(first);

        await db.SaveChangesAsync();

        // Same exchange + same ticker, but different ID.
        var duplicate = new StockListing(
            company.CompanyId,
            new TickerSymbol("MSFT"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        db.StockListings.Add(duplicate);

        // Act & Assert
        await Assert.ThrowsAsync<DbUpdateException>(
            () => db.SaveChangesAsync());
    }

    #endregion

    #region Repository Add Operations Tests

    [Fact]
    public async Task AddCompanyAsync_WhenValidCompany_Persists()
    {
        // Arrange
        var company = new Company("Apple Inc.", "US");

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new StockCatalogRepository(db);
            await repository.AddCompanyAsync(company);
            await db.SaveChangesAsync();
        }

        // Assert: verify persistence with new DbContext
        await using (var db = _fixture.CreateDbContext())
        {
            var persistedCompany = await db.Companies
                .SingleOrDefaultAsync(c => c.CompanyId == company.CompanyId);

            Assert.NotNull(persistedCompany);
            Assert.Equal("Apple Inc.", persistedCompany.Name);
            Assert.Equal("US", persistedCompany.CountryCode);
        }
    }

    [Fact]
    public async Task AddCompanyAsync_WithoutACountry_PersistsTheCountryAsNull()
    {
        // Arrange: a fund registered without a company profile, so its country is unknown
        var company = new Company("SPDR S&P 500 ETF TRUST", null);

        // Act: the column has to accept NULL, which takes the migration
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new StockCatalogRepository(db);
            await repository.AddCompanyAsync(company);
            await db.SaveChangesAsync();
        }

        // Assert: verify persistence with new DbContext
        await using (var db = _fixture.CreateDbContext())
        {
            var persistedCompany = await db.Companies
                .SingleOrDefaultAsync(c => c.CompanyId == company.CompanyId);

            Assert.NotNull(persistedCompany);
            Assert.Null(persistedCompany.CountryCode);
        }
    }

    [Fact]
    public async Task AddStockListingAsync_WhenValidListing_Persists()
    {
        // Arrange
        var company = new Company("Google LLC", "US");
        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("GOOGL"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            db.Companies.Add(company);
            var repository = new StockCatalogRepository(db);
            await repository.AddStockListingAsync(listing);
            await db.SaveChangesAsync();
        }

        // Assert: verify persistence with new DbContext
        await using (var db = _fixture.CreateDbContext())
        {
            var persistedListing = await db.StockListings
                .SingleOrDefaultAsync(s => s.StockListingId == listing.StockListingId);

            Assert.NotNull(persistedListing);
            Assert.Equal(company.CompanyId, persistedListing.CompanyId);
            Assert.Equal("GOOGL", persistedListing.Symbol.Value);
            Assert.Equal("XNAS", persistedListing.Exchange.Value);
            Assert.Equal("USD", persistedListing.Currency.Value);
            Assert.True(persistedListing.IsActive);
        }
    }

    #endregion

    #region Repository Query Tests

    [Fact]
    public async Task GetListingIdAsync_WhenStockExists_ReturnsCorrectId()
    {
        // Arrange
        var company = new Company("Tesla Inc.", "US");
        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("TSLA"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        var stockRef = new StockReference(
            new TickerSymbol("TSLA"),
            new ExchangeCode("XNAS"));

        await using (var db = _fixture.CreateDbContext())
        {
            db.Companies.Add(company);
            db.StockListings.Add(listing);
            await db.SaveChangesAsync();
        }

        // Act
        Guid? result = null;
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new StockCatalogRepository(db);
            result = await repository.GetListingIdAsync(stockRef);
        }

        // Assert
        Assert.NotNull(result);
        Assert.Equal(listing.StockListingId, result.Value);
    }

    [Fact]
    public async Task GetListingIdAsync_WhenStockNotExists_ReturnsNull()
    {
        // Arrange
        var stockRef = new StockReference(
            new TickerSymbol("NONEXIST"),
            new ExchangeCode("XNAS"));

        // Act
        Guid? result = null;
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new StockCatalogRepository(db);
            result = await repository.GetListingIdAsync(stockRef);
        }

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetListingIdAsync_WhenSymbolDifferent_ReturnsNull()
    {
        // Arrange
        var company = new Company("Sony Group Corporation", "JP");
        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("SONY"),
            new ExchangeCode("XJPX"),
            new CurrencyCode("JPY"));

        await using (var db = _fixture.CreateDbContext())
        {
            db.Companies.Add(company);
            db.StockListings.Add(listing);
            await db.SaveChangesAsync();
        }

        // Act: query with different symbol, same exchange
        Guid? result = null;
        await using (var db = _fixture.CreateDbContext())
        {
            var differentSymbol = new StockReference(
                new TickerSymbol("DIFFERENT"),
                new ExchangeCode("XJPX"));

            var repository = new StockCatalogRepository(db);
            result = await repository.GetListingIdAsync(differentSymbol);
        }

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetListingIdAsync_WhenExchangeDifferent_ReturnsNull()
    {
        // Arrange
        var company = new Company("Samsung Electronics", "KR");
        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("SSNLF"),
            new ExchangeCode("PINK"),
            new CurrencyCode("USD"));

        await using (var db = _fixture.CreateDbContext())
        {
            db.Companies.Add(company);
            db.StockListings.Add(listing);
            await db.SaveChangesAsync();
        }

        // Act: query with same symbol, different exchange
        Guid? result = null;
        await using (var db = _fixture.CreateDbContext())
        {
            var differentExchange = new StockReference(
                new TickerSymbol("SSNLF"),
                new ExchangeCode("XKRX"));

            var repository = new StockCatalogRepository(db);
            result = await repository.GetListingIdAsync(differentExchange);
        }

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetStoredListingAsync_WhenStored_ReturnsItAsAListingFromTheAppCatalogue()
    {
        // Arrange
        var company = new Company("Apple Inc", "US");
        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("AAPL"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        var stockRef = new StockReference(
            new TickerSymbol("AAPL"),
            new ExchangeCode("XNAS"));

        await using (var db = _fixture.CreateDbContext())
        {
            db.Companies.Add(company);
            db.StockListings.Add(listing);
            await db.SaveChangesAsync();
        }

        // Act
        VerifiedStockListing? result;
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new StockCatalogRepository(db);
            result = await repository.GetStoredListingAsync(stockRef);
        }

        // Assert: records compare by value, so this checks every field, the company's name included
        var expected = new VerifiedStockListing(
            stockRef, new CurrencyCode("USD"), "AAPL", VerifiedStockListing.AppCatalogue, "Apple Inc");
        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task GetStoredListingAsync_WhenNotStored_ReturnsNull()
    {
        // Arrange
        var stockRef = new StockReference(
            new TickerSymbol("NONEXIST"),
            new ExchangeCode("XNAS"));

        // Act
        VerifiedStockListing? result;
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new StockCatalogRepository(db);
            result = await repository.GetStoredListingAsync(stockRef);
        }

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetStoredListingAsync_WhenOnlyTheSymbolMatches_ReturnsNull()
    {
        // Arrange: stored on Nasdaq
        var company = new Company("Apple Inc", "US");
        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("AAPL"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        await using (var db = _fixture.CreateDbContext())
        {
            db.Companies.Add(company);
            db.StockListings.Add(listing);
            await db.SaveChangesAsync();
        }

        // Act: same symbol, asked for on NYSE
        VerifiedStockListing? result;
        await using (var db = _fixture.CreateDbContext())
        {
            var otherExchange = new StockReference(
                new TickerSymbol("AAPL"),
                new ExchangeCode("XNYS"));

            var repository = new StockCatalogRepository(db);
            result = await repository.GetStoredListingAsync(otherExchange);
        }

        // Assert
        Assert.Null(result);
    }

    #endregion

    #region Aggregate Persistence Tests

    [Fact]
    public async Task StockListing_ChangeSymbol_PersistedAcrossContexts()
    {
        // Arrange
        var company = new Company("Meta Platforms", "US");
        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("FB"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        await using (var db = _fixture.CreateDbContext())
        {
            db.Companies.Add(company);
            db.StockListings.Add(listing);
            await db.SaveChangesAsync();
        }

        // Act: change symbol
        await using (var db = _fixture.CreateDbContext())
        {
            var persistedListing = await db.StockListings
                .SingleAsync(s => s.StockListingId == listing.StockListingId);

            persistedListing.ChangeSymbol(new TickerSymbol("META"));
            await db.SaveChangesAsync();
        }

        // Assert: verify change persisted
        await using (var db = _fixture.CreateDbContext())
        {
            var reloadedListing = await db.StockListings
                .SingleAsync(s => s.StockListingId == listing.StockListingId);

            Assert.Equal("META", reloadedListing.Symbol.Value);
        }
    }

    [Fact]
    public async Task StockListing_Deactivate_PersistedAcrossContexts()
    {
        // Arrange
        var company = new Company("Netflix Inc.", "US");
        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("NFLX"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        Assert.True(listing.IsActive); // Verify initial state

        await using (var db = _fixture.CreateDbContext())
        {
            db.Companies.Add(company);
            db.StockListings.Add(listing);
            await db.SaveChangesAsync();
        }

        // Act: deactivate
        await using (var db = _fixture.CreateDbContext())
        {
            var persistedListing = await db.StockListings
                .SingleAsync(s => s.StockListingId == listing.StockListingId);

            persistedListing.Deactivate();
            await db.SaveChangesAsync();
        }

        // Assert: verify deactivation persisted
        await using (var db = _fixture.CreateDbContext())
        {
            var reloadedListing = await db.StockListings
                .SingleAsync(s => s.StockListingId == listing.StockListingId);

            Assert.False(reloadedListing.IsActive);
        }
    }

    [Fact]
    public async Task StockListing_Reactivate_PersistedAcrossContexts()
    {
        // Arrange
        var company = new Company("Amazon.com Inc.", "US");
        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("AMZN"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        await using (var db = _fixture.CreateDbContext())
        {
            db.Companies.Add(company);
            db.StockListings.Add(listing);
            await db.SaveChangesAsync();
        }

        // Act: deactivate then reactivate
        await using (var db = _fixture.CreateDbContext())
        {
            var persistedListing = await db.StockListings
                .SingleAsync(s => s.StockListingId == listing.StockListingId);

            persistedListing.Deactivate();
            Assert.False(persistedListing.IsActive);

            persistedListing.Reactivate();
            Assert.True(persistedListing.IsActive);

            await db.SaveChangesAsync();
        }

        // Assert: verify reactivation persisted
        await using (var db = _fixture.CreateDbContext())
        {
            var reloadedListing = await db.StockListings
                .SingleAsync(s => s.StockListingId == listing.StockListingId);

            Assert.True(reloadedListing.IsActive);
        }
    }

    #endregion

}
