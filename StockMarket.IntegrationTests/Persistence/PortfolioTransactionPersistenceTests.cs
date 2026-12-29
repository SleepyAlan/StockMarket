using Microsoft.EntityFrameworkCore;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.Identity;
using StockMarket.Infrastructure.Persistence;
using StockMarket.Infrastructure.Persistence.Repositories;
using StockMarket.IntegrationTests.Fixtures;
using System.Data.Common;

namespace StockMarket.IntegrationTests.Persistence;

/// <summary>
/// Portfolio transactions against a real SQL Server: what the table stores, the rules it enforces on its own (one row
/// per sequence number, the check constraint, the cascades), and the repository method that loads them.
/// </summary>
public sealed class PortfolioTransactionPersistenceTests :
    IClassFixture<SqlServerFixture>,
    IAsyncLifetime
{
    private const string CheckConstraint = "CK_PortfolioTransactions_Type";

    private static readonly CurrencyCode Usd = new("USD");
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 15);

    private readonly SqlServerFixture _fixture;

    public PortfolioTransactionPersistenceTests(SqlServerFixture fixture)
    {
        _fixture = fixture;
    }

    // Runs before each test in this class: an empty database with every migration applied.
    public async Task InitializeAsync()
    {
        await using var db = _fixture.CreateDbContext();

        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    #region What it stores

    [Fact]
    public async Task SaveChanges_WithADeposit_StoresEveryField()
    {
        // Arrange
        var portfolio = NewPortfolio();
        portfolio.RecordDeposit(Dollars(1500.50m), new DateOnly(2026, 12, 1), Now);
        var recorded = portfolio.Transactions.Single();

        // Act
        await SaveAsync(NewUser(portfolio.UserId), portfolio);

        // Assert: read back through a new context, so nothing comes from the first one's tracker
        await using var db = _fixture.CreateDbContext();
        var stored = await db.PortfolioTransactions.SingleAsync();
        Assert.Equal(recorded.PortfolioTransactionId, stored.PortfolioTransactionId);
        Assert.Equal(portfolio.PortfolioId, stored.PortfolioId);
        Assert.Equal(PortfolioTransactionType.Deposit, stored.Type);
        Assert.Equal(new DateOnly(2026, 12, 1), stored.Date);
        Assert.Equal(1, stored.Sequence);
        Assert.Equal(1500.50m, stored.Amount);
        Assert.Equal(Now, stored.RecordedAtUtc);
        Assert.Equal(TimeSpan.Zero, stored.RecordedAtUtc.Offset); // DateTimeOffset equality ignores the offset
    }

    [Fact]
    public async Task SaveChanges_WithTheLargestAmountAndEarliestDate_StoresBothExactly()
    {
        // Arrange
        var portfolio = NewPortfolio();
        portfolio.RecordDeposit(Dollars(PortfolioTransaction.MaxAmount), PortfolioTransaction.EarliestDate, Now);

        // Act
        await SaveAsync(NewUser(portfolio.UserId), portfolio);

        // Assert
        await using var db = _fixture.CreateDbContext();
        var stored = await db.PortfolioTransactions.SingleAsync();
        Assert.Equal(PortfolioTransaction.MaxAmount, stored.Amount);
        Assert.Equal(PortfolioTransaction.EarliestDate, stored.Date);
    }

    [Fact]
    public async Task SaveChanges_WithADeposit_StoresTheTypeByName()
    {
        // Arrange
        var portfolio = NewPortfolio();
        portfolio.RecordDeposit(Dollars(1500m), Today, Now);

        // Act
        await SaveAsync(NewUser(portfolio.UserId), portfolio);

        // Assert: plain SQL, because reading through the entity converts it back whatever the column holds
        await using var db = _fixture.CreateDbContext();
        var type = await db.Database
            .SqlQuery<string>($"SELECT [Type] AS [Value] FROM [PortfolioTransactions]")
            .SingleAsync();
        Assert.Equal("Deposit", type);
    }

    #endregion

    #region Constraints and cascades

    [Fact]
    public async Task SaveChanges_WhenTwoDepositsTakeTheSameSequence_ThrowsForTheSecond()
    {
        // Arrange: two requests load the portfolio before either saves, so both make their deposit number 1
        var portfolio = NewPortfolio();
        await SaveAsync(NewUser(portfolio.UserId), portfolio);
        await using var firstDb = _fixture.CreateDbContext();
        await using var secondDb = _fixture.CreateDbContext();
        var first = await LoadAsync(firstDb, portfolio.PortfolioId);
        var second = await LoadAsync(secondDb, portfolio.PortfolioId);
        first.RecordDeposit(Dollars(100m), Today, Now);
        second.RecordDeposit(Dollars(200m), Today, Now);
        await firstDb.SaveChangesAsync();

        // Act
        var act = () => secondDb.SaveChangesAsync();

        // Assert: the unique index refuses it, so a balance can never be built on two "first" transactions
        await Assert.ThrowsAsync<DbUpdateException>(act);
    }

    [Fact]
    public async Task SaveChanges_WithTheSameSequenceInTwoPortfolios_StoresBoth()
    {
        // Arrange: each portfolio counts from 1
        var retirement = NewPortfolio();
        var brokerage = new Portfolio(retirement.UserId, "Brokerage", Usd, Now);
        retirement.RecordDeposit(Dollars(100m), Today, Now);
        brokerage.RecordDeposit(Dollars(200m), Today, Now);

        // Act
        await SaveAsync(NewUser(retirement.UserId), retirement, brokerage);

        // Assert
        await using var db = _fixture.CreateDbContext();
        Assert.Equal(2, await db.PortfolioTransactions.CountAsync(x => x.Sequence == 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    public async Task ExecuteUpdate_ToAnAmountThatIsNotPositive_BreaksTheCheckConstraint(int amount)
    {
        // Arrange
        await SaveAPortfolioWithADepositAsync();
        await using var db = _fixture.CreateDbContext();

        // Act: a plain UPDATE, which goes around the domain as a script or another app could
        var act = () => db.PortfolioTransactions.ExecuteUpdateAsync(
            row => row.SetProperty(x => x.Amount, (decimal)amount));

        // Assert: DbException is the base of SQL Server's own SqlException; the message names the constraint
        var exception = await Assert.ThrowsAnyAsync<DbException>(act);
        Assert.Contains(CheckConstraint, exception.Message);
    }

    [Fact]
    public async Task ExecuteUpdate_ToAnUnknownType_BreaksTheCheckConstraint()
    {
        // Arrange
        await SaveAPortfolioWithADepositAsync();
        await using var db = _fixture.CreateDbContext();

        // Act: zero is what a type nobody set would be, and no member has that value
        var act = () => db.PortfolioTransactions.ExecuteUpdateAsync(
            row => row.SetProperty(x => x.Type, default(PortfolioTransactionType)));

        // Assert
        var exception = await Assert.ThrowsAnyAsync<DbException>(act);
        Assert.Contains(CheckConstraint, exception.Message);
    }

    [Fact]
    public async Task DeletingAPortfolio_DeletesItsTransactions()
    {
        // Arrange
        var portfolio = await SaveAPortfolioWithADepositAsync();

        // Act: a plain DELETE, so the database's cascade does the work, not EF Core's change tracker
        await using (var db = _fixture.CreateDbContext())
        {
            await db.Portfolios.Where(x => x.PortfolioId == portfolio.PortfolioId).ExecuteDeleteAsync();
        }

        // Assert
        await using (var db = _fixture.CreateDbContext())
        {
            Assert.False(await db.PortfolioTransactions.AnyAsync());
        }
    }

    [Fact]
    public async Task DeletingAUser_DeletesTheirTransactions()
    {
        // Arrange
        var portfolio = await SaveAPortfolioWithADepositAsync();

        // Act: the cascade runs through the portfolio
        await using (var db = _fixture.CreateDbContext())
        {
            await db.Users.Where(x => x.Id == portfolio.UserId).ExecuteDeleteAsync();
        }

        // Assert
        await using (var db = _fixture.CreateDbContext())
        {
            Assert.False(await db.PortfolioTransactions.AnyAsync());
        }
    }

    #endregion

    #region Repository GetPortfolioByIdAsync

    [Fact]
    public async Task GetPortfolioByIdAsync_ReturnsThePortfolioWithAllItsTransactions()
    {
        // Arrange
        var portfolio = NewPortfolio();
        portfolio.RecordDeposit(Dollars(100m), Today, Now);
        portfolio.RecordDeposit(Dollars(200m), Today, Now);
        await SaveAsync(NewUser(portfolio.UserId), portfolio);

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioRepository(db).GetPortfolioByIdAsync(portfolio.PortfolioId);

        // Assert
        Assert.NotNull(actual);
        Assert.Equal("Retirement", actual.Name);
        Assert.Equal(portfolio.UserId, actual.UserId);
        Assert.Equal([100m, 200m], actual.Transactions.OrderBy(x => x.Sequence).Select(x => x.Amount));
    }

    [Fact]
    public async Task GetPortfolioByIdAsync_ThenADepositAndSave_InsertsItAfterTheStoredOnes()
    {
        // Arrange
        var portfolio = await SaveAPortfolioWithADepositAsync();

        // Act: what the handler does. Two mapping mistakes end here: without Include the new deposit would be another
        // number 1, and without ValueGeneratedNever EF Core would take its ready-made id for an existing row and
        // send an UPDATE that matches nothing.
        await using (var db = _fixture.CreateDbContext())
        {
            var loaded = await LoadAsync(db, portfolio.PortfolioId);
            loaded.RecordDeposit(Dollars(200m), Today, Now);
            await db.SaveChangesAsync();
        }

        // Assert
        await using (var db = _fixture.CreateDbContext())
        {
            var sequences = await db.PortfolioTransactions.Select(x => x.Sequence).Order().ToListAsync();
            Assert.Equal([1, 2], sequences);
        }
    }

    [Fact]
    public async Task GetPortfolioByIdAsync_WhenNoPortfolioHasTheId_ReturnsNull()
    {
        // Arrange: there is a portfolio, just not this one
        await SaveAPortfolioWithADepositAsync();

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioRepository(db).GetPortfolioByIdAsync(Guid.CreateVersion7());

        // Assert
        Assert.Null(actual);
    }

    [Fact]
    public async Task GetPortfolioByIdAsync_WithACanceledToken_ThrowsOperationCanceledException()
    {
        // Arrange: canceled before the call, so the query only succeeds if the token never reaches EF Core
        var portfolio = await SaveAPortfolioWithADepositAsync();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await using var db = _fixture.CreateDbContext();

        // Act
        var act = () => new PortfolioRepository(db).GetPortfolioByIdAsync(portfolio.PortfolioId, cts.Token);

        // Assert: ThrowsAny, because the provider may throw TaskCanceledException, a subclass
        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
    }

    #endregion

    #region Helpers

    /// <summary>Saves a new user's portfolio that already has one deposit of $100.</summary>
    private async Task<Portfolio> SaveAPortfolioWithADepositAsync()
    {
        var portfolio = NewPortfolio();
        portfolio.RecordDeposit(Dollars(100m), Today, Now);
        await SaveAsync(NewUser(portfolio.UserId), portfolio);
        return portfolio;
    }

    /// <summary>The portfolio through the repository, as the handler loads it.</summary>
    private static async Task<Portfolio> LoadAsync(ApplicationDbContext db, Guid portfolioId)
    {
        var portfolio = await new PortfolioRepository(db).GetPortfolioByIdAsync(portfolioId);
        Assert.NotNull(portfolio);
        return portfolio;
    }

    /// <summary>Adds the entities through one new context and saves them together.</summary>
    private async Task SaveAsync(params object[] entities)
    {
        await using var db = _fixture.CreateDbContext();
        db.AddRange(entities);
        await db.SaveChangesAsync();
    }

    private static Portfolio NewPortfolio() => new(Guid.CreateVersion7(), "Retirement", Usd, Now);

    private static Money Dollars(decimal amount) => new(amount, Usd);

    private static ApplicationUser NewUser(Guid id) => new()
    {
        Id = id,
        UserName = $"user-{id:N}",
        NormalizedUserName = $"USER-{id:N}".ToUpperInvariant()
    };

    #endregion
}
