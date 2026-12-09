using Microsoft.EntityFrameworkCore;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models;
using StockMarket.Domain.Entities;
using StockMarket.Domain.Exceptions;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.Identity;
using StockMarket.Infrastructure.Persistence.Queries;
using StockMarket.Infrastructure.Persistence.Repositories;
using StockMarket.IntegrationTests.Fixtures;

namespace StockMarket.IntegrationTests.Persistence;

public sealed class WatchlistPersistenceTests :
    IClassFixture<SqlServerFixture>,
    IAsyncLifetime
{
    private readonly SqlServerFixture _fixture;

    public WatchlistPersistenceTests(SqlServerFixture fixture)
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

    #region Repository GetWatchlistByIdAsync Tests

    [Fact]
    public async Task GetWatchlistByIdAsync_WhenWatchlistExists_LoadsItems()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();

        var company = new Company("Microsoft Corporation", "US");

        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("MSFT"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        var watchlist = new Watchlist(userId, "Tech Stocks");

        watchlist.AddStock(listing.StockListingId);

        // Save the initial entities.
        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(new ApplicationUser
            {
                Id = userId,
                UserName = $"user-{userId:N}",
                NormalizedUserName = $"USER-{userId:N}".ToUpperInvariant()
            });

            db.Companies.Add(company);
            db.StockListings.Add(listing);

            var repository = new WatchlistRepository(db);

            await repository.AddAsync(watchlist);
            await db.SaveChangesAsync();
        }

        // Act: create a completely new DbContext.
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);

            var actual = await repository.GetWatchlistByIdAsync(watchlist.WatchlistId);

            // Assert
            Assert.NotNull(actual);
            Assert.Equal(watchlist.WatchlistId, actual.WatchlistId);
            Assert.Equal("Tech Stocks", actual.Name);
            var item = Assert.Single(actual.Items);
            Assert.Equal(listing.StockListingId, item.StockListingId);

            // Verify the aggregate's loaded items are
            // available to enforce its business rules.
            Assert.Throws<StockAlreadyInWatchlistException>(
                () => actual.AddStock(listing.StockListingId));
        }
    }

    [Fact]
    public async Task GetWatchlistByIdAsync_WhenWatchlistDoesNotExist_ReturnsNull()
    {
        // Arrange
        var nonExistentWatchlistId = Guid.CreateVersion7();

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);
            var actual = await repository.GetWatchlistByIdAsync(nonExistentWatchlistId);

            // Assert
            Assert.Null(actual);
        }
    }

    #endregion

    #region Repository WatchlistExistsByNameAsync Tests

    [Fact]
    public async Task WatchlistExistsByNameAsync_WhenWatchlistExists_ReturnsTrue()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        var watchlistName = "Tech Stocks";

        var watchlist = new Watchlist(userId, watchlistName);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(new ApplicationUser
            {
                Id = userId,
                UserName = $"user-{userId:N}",
                NormalizedUserName = $"USER-{userId:N}".ToUpperInvariant()
            });

            var repository = new WatchlistRepository(db);
            await repository.AddAsync(watchlist);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);
            var exists = await repository.WatchlistExistsByNameAsync(userId, watchlistName);

            // Assert
            Assert.True(exists);
        }
    }

    [Fact]
    public async Task WatchlistExistsByNameAsync_WhenWatchlistNotExists_ReturnsFalse()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(new ApplicationUser
            {
                Id = userId,
                UserName = $"user-{userId:N}",
                NormalizedUserName = $"USER-{userId:N}".ToUpperInvariant()
            });

            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);
            var exists = await repository.WatchlistExistsByNameAsync(userId, "NonExistent");

            // Assert
            Assert.False(exists);
        }
    }

    [Fact]
    public async Task WatchlistExistsByNameAsync_WhenSameNameDifferentUsers_ReturnsIndividualResults()
    {
        // Arrange
        Guid userAId = Guid.CreateVersion7();
        Guid userBId = Guid.CreateVersion7();
        var watchlistName = "Tech Stocks";

        var watchlistA = new Watchlist(userAId, watchlistName);
        var watchlistB = new Watchlist(userBId, watchlistName);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.AddRange(
                new ApplicationUser
                {
                    Id = userAId,
                    UserName = $"user-{userAId:N}",
                    NormalizedUserName = $"USER-{userAId:N}".ToUpperInvariant()
                },
                new ApplicationUser
                {
                    Id = userBId,
                    UserName = $"user-{userBId:N}",
                    NormalizedUserName = $"USER-{userBId:N}".ToUpperInvariant()
                });

            var repository = new WatchlistRepository(db);
            await repository.AddAsync(watchlistA);
            await repository.AddAsync(watchlistB);
            await db.SaveChangesAsync();
        }

        // Act & Assert
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);

            // User A should find their watchlist
            var existsForUserA = await repository.WatchlistExistsByNameAsync(userAId, watchlistName);
            Assert.True(existsForUserA);

            // User B should also find their watchlist
            var existsForUserB = await repository.WatchlistExistsByNameAsync(userBId, watchlistName);
            Assert.True(existsForUserB);

            // User C should not find the watchlist
            Guid userCId = Guid.CreateVersion7();
            var existsForUserC = await repository.WatchlistExistsByNameAsync(userCId, watchlistName);
            Assert.False(existsForUserC);
        }
    }

    #endregion

    #region Repository AddAsync Tests

    [Fact]
    public async Task AddAsync_WhenMultipleWatchlistsForSameUser_PersistsAll()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        var watchlist1 = new Watchlist(userId, "Tech Stocks");
        var watchlist2 = new Watchlist(userId, "Financial Stocks");
        var watchlist3 = new Watchlist(userId, "Energy Stocks");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(new ApplicationUser
            {
                Id = userId,
                UserName = $"user-{userId:N}",
                NormalizedUserName = $"USER-{userId:N}".ToUpperInvariant()
            });

            var repository = new WatchlistRepository(db);
            await repository.AddAsync(watchlist1);
            await repository.AddAsync(watchlist2);
            await repository.AddAsync(watchlist3);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            int count = await db.Watchlists
                .CountAsync(x => x.UserId == userId);

            // Assert
            Assert.Equal(3, count);
            var watchlists = await db.Watchlists
                .Where(x => x.UserId == userId)
                .OrderBy(x => x.Name)
                .ToListAsync();

            Assert.Collection(watchlists,
                w => Assert.Equal("Energy Stocks", w.Name),
                w => Assert.Equal("Financial Stocks", w.Name),
                w => Assert.Equal("Tech Stocks", w.Name));
        }
    }

    [Fact]
    public async Task AddAsync_WithConcurrentInserts_AllPersist()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        var watchlistIds = new List<Guid>();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(new ApplicationUser
            {
                Id = userId,
                UserName = $"user-{userId:N}",
                NormalizedUserName = $"USER-{userId:N}".ToUpperInvariant()
            });

            await db.SaveChangesAsync();
        }

        // Act: add multiple watchlists concurrently
        var tasks = Enumerable.Range(1, 5)
            .Select(async i =>
            {
                await using var db = _fixture.CreateDbContext();
                var watchlist = new Watchlist(userId, $"Watchlist {i}");
                watchlistIds.Add(watchlist.WatchlistId);

                var repository = new WatchlistRepository(db);
                await repository.AddAsync(watchlist);
                await db.SaveChangesAsync();
            })
            .ToList();

        await Task.WhenAll(tasks);

        // Assert: verify all watchlists persisted
        await using (var db = _fixture.CreateDbContext())
        {
            int count = await db.Watchlists
                .CountAsync(x => x.UserId == userId);

            Assert.Equal(5, count);

            var persistedIds = await db.Watchlists
                .Where(x => x.UserId == userId)
                .Select(x => x.WatchlistId)
                .ToListAsync();

            foreach (var id in watchlistIds)
            {
                Assert.Contains(id, persistedIds);
            }
        }
    }

    #endregion

    #region Aggregate RemoveStock Tests

    [Fact]
    public async Task RemoveStock_WhenSaved_DeletesWatchlistItem()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();

        var company = new Company("Apple Inc.", "US");

        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("AAPL"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        var watchlist = new Watchlist(userId, "Tech Stocks");

        watchlist.AddStock(listing.StockListingId);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(new ApplicationUser
            {
                Id = userId,
                UserName = $"user-{userId:N}",
                NormalizedUserName = $"USER-{userId:N}".ToUpperInvariant()
            });

            db.Companies.Add(company);
            db.StockListings.Add(listing);
            db.Watchlists.Add(watchlist);

            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);

            var actual = await repository
                .GetWatchlistByIdAsync(watchlist.WatchlistId);

            Assert.NotNull(actual);

            actual.RemoveStock(listing.StockListingId);

            await db.SaveChangesAsync();
        }

        // Assert: verify using another fresh DbContext.
        await using (var db = _fixture.CreateDbContext())
        {
            int itemCount = await db.WatchlistItems
                .CountAsync(x => x.WatchlistId == watchlist.WatchlistId);

            Assert.Equal(0, itemCount);
        }
    }

    [Fact]
    public async Task RemoveStock_WhenStockNotExists_ThrowsStockNotInWatchlistException()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        var watchlist = new Watchlist(userId, "Tech Stocks");
        var nonExistentStockId = Guid.CreateVersion7();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(new ApplicationUser
            {
                Id = userId,
                UserName = $"user-{userId:N}",
                NormalizedUserName = $"USER-{userId:N}".ToUpperInvariant()
            });

            db.Watchlists.Add(watchlist);
            await db.SaveChangesAsync();
        }

        // Act & Assert
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);
            var actual = await repository.GetWatchlistByIdAsync(watchlist.WatchlistId);

            Assert.NotNull(actual);
            Assert.Throws<StockNotInWatchlistException>(
                () => actual.RemoveStock(nonExistentStockId));
        }
    }

    #endregion

    #region Aggregate Rename Tests

    [Fact]
    public async Task Rename_WhenValidName_UpdatesAndPersists()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        var watchlist = new Watchlist(userId, "Tech Stocks");
        var newName = "Technology Companies";

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(new ApplicationUser
            {
                Id = userId,
                UserName = $"user-{userId:N}",
                NormalizedUserName = $"USER-{userId:N}".ToUpperInvariant()
            });

            db.Watchlists.Add(watchlist);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);
            var actual = await repository.GetWatchlistByIdAsync(watchlist.WatchlistId);

            Assert.NotNull(actual);
            actual.Rename(newName);
            await db.SaveChangesAsync();
        }

        // Assert: verify rename persisted with new DbContext
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);
            var actual = await repository.GetWatchlistByIdAsync(watchlist.WatchlistId);

            Assert.NotNull(actual);
            Assert.Equal(newName, actual.Name);
        }
    }

    #endregion

    #region Aggregate AddStock Tests

    [Fact]
    public async Task AddStock_WhenDuplicateStock_ThrowsStockAlreadyInWatchlistException()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        var company = new Company("Apple Inc.", "US");
        var listing = new StockListing(
            company.CompanyId,
            new TickerSymbol("AAPL"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        var watchlist = new Watchlist(userId, "Tech Stocks");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(new ApplicationUser
            {
                Id = userId,
                UserName = $"user-{userId:N}",
                NormalizedUserName = $"USER-{userId:N}".ToUpperInvariant()
            });

            db.Companies.Add(company);
            db.StockListings.Add(listing);
            db.Watchlists.Add(watchlist);

            await db.SaveChangesAsync();
        }

        // Act & Assert
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);
            var actual = await repository.GetWatchlistByIdAsync(watchlist.WatchlistId);

            Assert.NotNull(actual);

            // Add stock first time - should succeed
            actual.AddStock(listing.StockListingId);

            // Add same stock second time - should throw
            Assert.Throws<StockAlreadyInWatchlistException>(
                () => actual.AddStock(listing.StockListingId));
        }
    }

    #endregion

    #region Comprehensive Integration Tests

    [Fact]
    public async Task GetWatchlistByIdAsync_PreservesAllAggregateInvariants_AfterModifications()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        var company1 = new Company("Microsoft Corporation", "US");
        var company2 = new Company("Apple Inc.", "US");

        var listing1 = new StockListing(
            company1.CompanyId,
            new TickerSymbol("MSFT"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        var listing2 = new StockListing(
            company2.CompanyId,
            new TickerSymbol("AAPL"),
            new ExchangeCode("XNAS"),
            new CurrencyCode("USD"));

        var watchlist = new Watchlist(userId, "Tech Stocks");
        watchlist.AddStock(listing1.StockListingId);
        watchlist.AddStock(listing2.StockListingId);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(new ApplicationUser
            {
                Id = userId,
                UserName = $"user-{userId:N}",
                NormalizedUserName = $"USER-{userId:N}".ToUpperInvariant()
            });

            db.Companies.AddRange(company1, company2);
            db.StockListings.AddRange(listing1, listing2);
            db.Watchlists.Add(watchlist);

            await db.SaveChangesAsync();
        }

        // Act: perform modifications in a new context
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);
            var actual = await repository.GetWatchlistByIdAsync(watchlist.WatchlistId);

            Assert.NotNull(actual);

            // Remove a stock
            actual.RemoveStock(listing2.StockListingId);

            // Rename watchlist
            actual.Rename("Updated Tech Stocks");

            await db.SaveChangesAsync();
        }

        // Assert: verify all modifications persisted and aggregate is valid
        await using (var db = _fixture.CreateDbContext())
        {
            var repository = new WatchlistRepository(db);
            var actual = await repository.GetWatchlistByIdAsync(watchlist.WatchlistId);

            Assert.NotNull(actual);
            Assert.Equal("Updated Tech Stocks", actual.Name);
            Assert.Single(actual.Items);
            Assert.Equal(listing1.StockListingId, actual.Items.First().StockListingId);

            // Verify aggregate invariants still enforced
            Assert.Throws<StockAlreadyInWatchlistException>(
                () => actual.AddStock(listing1.StockListingId));
        }
    }

    #endregion

    #region Queries GetByUserIdAsync Tests

    [Fact]
    public async Task GetByUserIdAsync_ReturnsOnlyThatUsersWatchlists()
    {
        // Arrange
        Guid ownerId = Guid.CreateVersion7();
        Guid otherUserId = Guid.CreateVersion7();
        var ownersWatchlist = new Watchlist(ownerId, "Tech Stocks");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.AddRange(NewUser(ownerId), NewUser(otherUserId));
            db.Watchlists.AddRange(ownersWatchlist, new Watchlist(otherUserId, "Energy"));
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetByUserIdAsync(ownerId);

            // Assert
            var summary = Assert.Single(actual);
            Assert.Equal(ownersWatchlist.WatchlistId, summary.Id);
            Assert.Equal("Tech Stocks", summary.Name);
            Assert.Equal(0, summary.StockCount);
        }
    }

    [Fact]
    public async Task GetByUserIdAsync_SortsByNameIgnoringCase()
    {
        // Arrange: in ordinal order "Date" would come before "banana"
        Guid userId = Guid.CreateVersion7();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            foreach (var name in new[] { "banana", "Date", "Apple", "cherry" })
            {
                db.Watchlists.Add(new Watchlist(userId, name));
            }

            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetByUserIdAsync(userId);

            // Assert
            Assert.Equal(new[] { "Apple", "banana", "cherry", "Date" }, actual.Select(summary => summary.Name));
        }
    }

    [Fact]
    public async Task GetByUserIdAsync_CountsTheStocksInEachWatchlist()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        var microsoft = new Company("Microsoft Corporation", "US");
        var apple = new Company("Apple Inc.", "US");
        var msft = new StockListing(
            microsoft.CompanyId, new TickerSymbol("MSFT"), new ExchangeCode("XNAS"), new CurrencyCode("USD"));
        var aapl = new StockListing(
            apple.CompanyId, new TickerSymbol("AAPL"), new ExchangeCode("XNAS"), new CurrencyCode("USD"));

        var tech = new Watchlist(userId, "Tech");
        tech.AddStock(msft.StockListingId);
        tech.AddStock(aapl.StockListingId);
        var empty = new Watchlist(userId, "Empty");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            db.Companies.AddRange(microsoft, apple);
            db.StockListings.AddRange(msft, aapl);
            db.Watchlists.AddRange(tech, empty);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetByUserIdAsync(userId);

            // Assert
            Assert.Equal(
                new[] { ("Empty", 0), ("Tech", 2) },
                actual.Select(summary => (summary.Name, summary.StockCount)));
        }
    }

    [Fact]
    public async Task GetByUserIdAsync_WhenUserHasNoWatchlists_ReturnsEmptyList()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetByUserIdAsync(userId);

            // Assert
            Assert.Empty(actual);
        }
    }

    private static ApplicationUser NewUser(Guid id) => new()
    {
        Id = id,
        UserName = $"user-{id:N}",
        NormalizedUserName = $"USER-{id:N}".ToUpperInvariant()
    };

    #endregion

    #region Queries GetDetailsAsync Tests

    [Fact]
    public async Task GetDetailsAsync_ReturnsTheNameAndEachStockWithItsCompanyAndAddedDate()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        var company = new Company("Microsoft Corporation", "US");
        var listing = new StockListing(
            company.CompanyId, new TickerSymbol("MSFT"), new ExchangeCode("XNAS"), new CurrencyCode("USD"));
        var watchlist = new Watchlist(userId, "Tech");
        watchlist.AddStock(listing.StockListingId);
        var addedAtUtc = watchlist.Items.Single().AddedAtUtc;

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            db.Companies.Add(company);
            db.StockListings.Add(listing);
            db.Watchlists.Add(watchlist);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetDetailsAsync(userId, watchlist.WatchlistId);

            // Assert
            Assert.NotNull(actual);
            Assert.Equal(watchlist.WatchlistId, actual.Id);
            Assert.Equal("Tech", actual.Name);
            var stock = Assert.Single(actual.Stocks);
            Assert.Equal(listing.StockListingId, stock.StockListingId);
            Assert.Equal(new TickerSymbol("MSFT"), stock.Symbol);
            Assert.Equal(new ExchangeCode("XNAS"), stock.Exchange);
            Assert.Equal("Microsoft Corporation", stock.CompanyName);
            Assert.Equal(addedAtUtc, stock.AddedAtUtc);
        }
    }

    [Fact]
    public async Task GetDetailsAsync_OrdersStocksBySymbolThenExchange()
    {
        // Arrange: added out of order, with "ABC" listed on two exchanges
        Guid userId = Guid.CreateVersion7();
        var company = new Company("Test Holdings", "US");
        var listings = new (string Symbol, string Mic)[] { (Symbol: "MSFT", Mic: "XNAS"), ("ABC", "XNYS"), ("AAPL", "XNAS"), ("ABC", "XNAS") }
            .Select(x => new StockListing(
                company.CompanyId, new TickerSymbol(x.Symbol), new ExchangeCode(x.Mic), new CurrencyCode("USD")))
            .ToList();
        var watchlist = new Watchlist(userId, "Tech");
        foreach (var listing in listings)
        {
            watchlist.AddStock(listing.StockListingId);
        }

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            db.Companies.Add(company);
            db.StockListings.AddRange(listings);
            db.Watchlists.Add(watchlist);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetDetailsAsync(userId, watchlist.WatchlistId);

            // Assert
            Assert.NotNull(actual);
            Assert.Equal(
                new[] { ("AAPL", "XNAS"), ("ABC", "XNAS"), ("ABC", "XNYS"), ("MSFT", "XNAS") },
                actual.Stocks.Select(stock => (stock.Symbol.Value, stock.Exchange.Value)));
        }
    }

    [Fact]
    public async Task GetDetailsAsync_ForAnotherUsersWatchlist_ReturnsNull()
    {
        // Arrange
        Guid ownerId = Guid.CreateVersion7();
        Guid otherUserId = Guid.CreateVersion7();
        var watchlist = new Watchlist(ownerId, "Tech");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.AddRange(NewUser(ownerId), NewUser(otherUserId));
            db.Watchlists.Add(watchlist);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetDetailsAsync(otherUserId, watchlist.WatchlistId);

            // Assert
            Assert.Null(actual);
        }
    }

    [Fact]
    public async Task GetDetailsAsync_ForAnUnknownId_ReturnsNull()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetDetailsAsync(userId, Guid.CreateVersion7());

            // Assert
            Assert.Null(actual);
        }
    }

    [Fact]
    public async Task GetDetailsAsync_ForAWatchlistWithNoStocks_ReturnsAnEmptyList()
    {
        // Arrange: an empty list, not null, which would turn "no stocks yet" into a 404
        Guid userId = Guid.CreateVersion7();
        var watchlist = new Watchlist(userId, "Tech");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            db.Watchlists.Add(watchlist);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetDetailsAsync(userId, watchlist.WatchlistId);

            // Assert
            Assert.NotNull(actual);
            Assert.Equal("Tech", actual.Name);
            Assert.Empty(actual.Stocks);
        }
    }

    #endregion

    #region Queries GetMembershipsAsync Tests

    [Fact]
    public async Task GetMembershipsAsync_MarksTheWatchlistsThatHoldTheStock()
    {
        // Arrange: Tech holds MSFT; Energy holds another stock on the same exchange
        Guid userId = Guid.CreateVersion7();
        var company = new Company("Test Holdings", "US");
        var msft = NewListing(company, "MSFT", "XNAS");
        var aapl = NewListing(company, "AAPL", "XNAS");
        var tech = new Watchlist(userId, "Tech");
        tech.AddStock(msft.StockListingId);
        var energy = new Watchlist(userId, "Energy");
        energy.AddStock(aapl.StockListingId);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            db.Companies.Add(company);
            db.StockListings.AddRange(msft, aapl);
            db.Watchlists.AddRange(tech, energy);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetMembershipsAsync(userId, Stock("MSFT", "XNAS"));

            // Assert: A to Z, each with its id
            Assert.Equal(
                new[] { (energy.WatchlistId, "Energy", false), (tech.WatchlistId, "Tech", true) },
                actual.Select(membership => (membership.Id, membership.Name, membership.ContainsStock)));
        }
    }

    [Fact]
    public async Task GetMembershipsAsync_SortsByNameIgnoringCase()
    {
        // Arrange: in ordinal order "Date" would come before "banana"
        Guid userId = Guid.CreateVersion7();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            foreach (var name in new[] { "banana", "Date", "Apple", "cherry" })
            {
                db.Watchlists.Add(new Watchlist(userId, name));
            }

            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetMembershipsAsync(userId, Stock("MSFT", "XNAS"));

            // Assert
            Assert.Equal(new[] { "Apple", "banana", "cherry", "Date" }, actual.Select(membership => membership.Name));
        }
    }

    [Fact]
    public async Task GetMembershipsAsync_MatchesTheExchangeAsWellAsTheSymbol()
    {
        // Arrange: Tech holds ABC on NYSE; the question is about ABC on Nasdaq, which is listed too
        Guid userId = Guid.CreateVersion7();
        var company = new Company("Test Holdings", "US");
        var onNyse = NewListing(company, "ABC", "XNYS");
        var onNasdaq = NewListing(company, "ABC", "XNAS");
        var tech = new Watchlist(userId, "Tech");
        tech.AddStock(onNyse.StockListingId);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            db.Companies.Add(company);
            db.StockListings.AddRange(onNyse, onNasdaq);
            db.Watchlists.Add(tech);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetMembershipsAsync(userId, Stock("ABC", "XNAS"));

            // Assert
            var membership = Assert.Single(actual);
            Assert.False(membership.ContainsStock);
        }
    }

    [Fact]
    public async Task GetMembershipsAsync_ForAStockNobodyHasAdded_MarksNoWatchlist()
    {
        // Arrange: ZZZZ has no listing at all, because only adding a stock registers it
        Guid userId = Guid.CreateVersion7();
        var company = new Company("Microsoft Corporation", "US");
        var msft = NewListing(company, "MSFT", "XNAS");
        var tech = new Watchlist(userId, "Tech");
        tech.AddStock(msft.StockListingId);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            db.Companies.Add(company);
            db.StockListings.Add(msft);
            db.Watchlists.Add(tech);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetMembershipsAsync(userId, Stock("ZZZZ", "XNAS"));

            // Assert: still every watchlist, each saying no
            var membership = Assert.Single(actual);
            Assert.Equal("Tech", membership.Name);
            Assert.False(membership.ContainsStock);
        }
    }

    [Fact]
    public async Task GetMembershipsAsync_ReturnsOnlyThatUsersWatchlists()
    {
        // Arrange: another user's watchlist holds the stock; the owner's doesn't
        Guid ownerId = Guid.CreateVersion7();
        Guid otherUserId = Guid.CreateVersion7();
        var company = new Company("Microsoft Corporation", "US");
        var msft = NewListing(company, "MSFT", "XNAS");
        var ownersWatchlist = new Watchlist(ownerId, "Tech");
        var othersWatchlist = new Watchlist(otherUserId, "Energy");
        othersWatchlist.AddStock(msft.StockListingId);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.AddRange(NewUser(ownerId), NewUser(otherUserId));
            db.Companies.Add(company);
            db.StockListings.Add(msft);
            db.Watchlists.AddRange(ownersWatchlist, othersWatchlist);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetMembershipsAsync(ownerId, Stock("MSFT", "XNAS"));

            // Assert: neither the other watchlist nor its stock shows through
            var membership = Assert.Single(actual);
            Assert.Equal(ownersWatchlist.WatchlistId, membership.Id);
            Assert.False(membership.ContainsStock);
        }
    }

    [Fact]
    public async Task GetMembershipsAsync_WhenUserHasNoWatchlists_ReturnsEmptyList()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Users.Add(NewUser(userId));
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            var actual = await new WatchlistQueries(db).GetMembershipsAsync(userId, Stock("MSFT", "XNAS"));

            // Assert
            Assert.Empty(actual);
        }
    }

    private static StockListing NewListing(Company company, string symbol, string mic) =>
        new(company.CompanyId, new TickerSymbol(symbol), new ExchangeCode(mic), new CurrencyCode("USD"));

    private static StockReference Stock(string symbol, string mic) =>
        new(new TickerSymbol(symbol), new ExchangeCode(mic));

    #endregion

}
