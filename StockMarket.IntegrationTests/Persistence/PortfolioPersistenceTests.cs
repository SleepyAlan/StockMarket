using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using StockMarket.Application.Common.Models.Portfolios;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.Identity;
using StockMarket.Infrastructure.Persistence.Queries;
using StockMarket.Infrastructure.Persistence.Repositories;
using StockMarket.IntegrationTests.Fixtures;
using System.Data.Common;

namespace StockMarket.IntegrationTests.Persistence;

/// <summary>
/// Portfolios against a real SQL Server: what the table stores, the unique (UserId, Name) index under the database's
/// case-insensitive collation, the cascade from accounts, and the repository and queries behind the portfolio pages.
/// </summary>
public sealed class PortfolioPersistenceTests :
    IClassFixture<SqlServerFixture>,
    IAsyncLifetime
{
    private static readonly CurrencyCode Usd = new("USD");
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 10, 18, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Dec1 = new(2026, 12, 1);
    private static readonly DateOnly Dec5 = new(2026, 12, 5);
    private static readonly DateOnly Dec8 = new(2026, 12, 8);

    private readonly SqlServerFixture _fixture;

    public PortfolioPersistenceTests(SqlServerFixture fixture)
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

    #region Table and constraints

    [Fact]
    public async Task SaveChanges_WithANewPortfolio_StoresEveryField()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        var portfolio = new Portfolio(userId, "Retirement", Usd, CreatedAt);

        // Act
        await SaveAsync(NewUser(userId), portfolio);

        // Assert: read back through a new context, so nothing comes from the first one's tracker
        await using var db = _fixture.CreateDbContext();
        var stored = await db.Portfolios.SingleAsync(x => x.PortfolioId == portfolio.PortfolioId);
        Assert.Equal(userId, stored.UserId);
        Assert.Equal("Retirement", stored.Name);
        Assert.Equal(Usd, stored.Currency);
        Assert.Equal(CreatedAt, stored.CreatedAtUtc);
        Assert.Equal(TimeSpan.Zero, stored.CreatedAtUtc.Offset); // DateTimeOffset equality ignores the offset
    }

    [Fact]
    public async Task SaveChanges_WithANameAtMaxLength_StoresAllOfIt()
    {
        // Arrange: the column must hold Portfolio.NameMaxLength characters
        Guid userId = Guid.CreateVersion7();
        var name = new string('a', Portfolio.NameMaxLength);
        var portfolio = new Portfolio(userId, name, Usd, CreatedAt);

        // Act
        await SaveAsync(NewUser(userId), portfolio);

        // Assert
        await using var db = _fixture.CreateDbContext();
        var storedName = await db.Portfolios
            .Where(x => x.PortfolioId == portfolio.PortfolioId)
            .Select(x => x.Name)
            .SingleAsync();
        Assert.Equal(name, storedName);
    }

    [Fact]
    public async Task SaveChanges_WithTheUsersNameInAnotherCase_ThrowsDbUpdateException()
    {
        // Arrange: the index backs up the handler's check, which two simultaneous requests can both pass. The
        // database's collation ignores case, so "RETIREMENT" is the same name.
        Guid userId = Guid.CreateVersion7();
        await SaveAsync(NewUser(userId), new Portfolio(userId, "Retirement", Usd, CreatedAt));

        // Act
        var act = () => SaveAsync(new Portfolio(userId, "RETIREMENT", Usd, CreatedAt));

        // Assert
        await Assert.ThrowsAsync<DbUpdateException>(act);
    }

    [Fact]
    public async Task SaveChanges_WithANameAnotherUserHas_StoresBoth()
    {
        // Arrange: names are unique per account, not across accounts
        Guid aliceId = Guid.CreateVersion7();
        Guid bobId = Guid.CreateVersion7();
        await SaveAsync(NewUser(aliceId), NewUser(bobId), new Portfolio(aliceId, "Retirement", Usd, CreatedAt));

        // Act
        await SaveAsync(new Portfolio(bobId, "Retirement", Usd, CreatedAt));

        // Assert
        await using var db = _fixture.CreateDbContext();
        Assert.Equal(2, await db.Portfolios.CountAsync(x => x.Name == "Retirement"));
    }

    [Fact]
    public async Task DeletingAUser_DeletesTheirPortfolios()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        await SaveAsync(
            NewUser(userId),
            new Portfolio(userId, "Retirement", Usd, CreatedAt),
            new Portfolio(userId, "Brokerage", Usd, CreatedAt));

        // Act: a plain DELETE, so the database's cascade does the work, not EF Core's change tracker
        await using (var db = _fixture.CreateDbContext())
        {
            await db.Users.Where(x => x.Id == userId).ExecuteDeleteAsync();
        }

        // Assert
        await using (var db = _fixture.CreateDbContext())
        {
            Assert.False(await db.Portfolios.AnyAsync(x => x.UserId == userId));
        }
    }

    #endregion

    #region Repository

    [Fact]
    public async Task AddAsync_ThenSaveChanges_PersistsThePortfolio()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        await SaveAsync(NewUser(userId));
        var portfolio = new Portfolio(userId, "Retirement", Usd, CreatedAt);

        // Act
        await using (var db = _fixture.CreateDbContext())
        {
            await new PortfolioRepository(db).AddAsync(portfolio);
            await db.SaveChangesAsync();
        }

        // Assert
        await using (var db = _fixture.CreateDbContext())
        {
            Assert.True(await db.Portfolios.AnyAsync(x => x.PortfolioId == portfolio.PortfolioId));
        }
    }

    [Theory]
    [InlineData("Retirement")]
    [InlineData("retirement")]
    [InlineData("RETIREMENT")]
    public async Task PortfolioExistsByNameAsync_WhenTheUserHasThatNameInAnyCase_ReturnsTrue(string name)
    {
        // Arrange: the comparison runs in SQL Server, whose default collation ignores case
        Guid userId = Guid.CreateVersion7();
        await SaveAsync(NewUser(userId), new Portfolio(userId, "Retirement", Usd, CreatedAt));

        // Act
        await using var db = _fixture.CreateDbContext();
        var exists = await new PortfolioRepository(db).PortfolioExistsByNameAsync(userId, name);

        // Assert
        Assert.True(exists);
    }

    [Fact]
    public async Task PortfolioExistsByNameAsync_WhenOnlyAnotherUserHasThatName_ReturnsFalse()
    {
        // Arrange
        Guid aliceId = Guid.CreateVersion7();
        Guid bobId = Guid.CreateVersion7();
        await SaveAsync(NewUser(aliceId), NewUser(bobId), new Portfolio(aliceId, "Retirement", Usd, CreatedAt));

        // Act
        await using var db = _fixture.CreateDbContext();
        var exists = await new PortfolioRepository(db).PortfolioExistsByNameAsync(bobId, "Retirement");

        // Assert
        Assert.False(exists);
    }

    [Fact]
    public async Task PortfolioExistsByNameAsync_WhenTheUserHasNoSuchName_ReturnsFalse()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        await SaveAsync(NewUser(userId), new Portfolio(userId, "Retirement", Usd, CreatedAt));

        // Act
        await using var db = _fixture.CreateDbContext();
        var exists = await new PortfolioRepository(db).PortfolioExistsByNameAsync(userId, "Brokerage");

        // Assert
        Assert.False(exists);
    }

    #endregion

    #region Queries GetByUserIdAsync

    [Fact]
    public async Task GetByUserIdAsync_ReturnsOnlyThatUsersPortfolios()
    {
        // Arrange
        Guid ownerId = Guid.CreateVersion7();
        Guid otherUserId = Guid.CreateVersion7();
        var ownersPortfolio = new Portfolio(ownerId, "Retirement", Usd, CreatedAt);
        await SaveAsync(
            NewUser(ownerId),
            NewUser(otherUserId),
            ownersPortfolio,
            new Portfolio(otherUserId, "Brokerage", Usd, CreatedAt));

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioQueries(db).GetByUserIdAsync(ownerId);

        // Assert
        var summary = Assert.Single(actual);
        Assert.Equal(ownersPortfolio.PortfolioId, summary.Id);
        Assert.Equal("Retirement", summary.Name);
        Assert.Equal(CreatedAt, summary.CreatedAtUtc);
    }

    [Fact]
    public async Task GetByUserIdAsync_SortsByNameIgnoringCase()
    {
        // Arrange: in ordinal order "Date" would come before "banana"
        Guid userId = Guid.CreateVersion7();
        await SaveAsync(
            NewUser(userId),
            new Portfolio(userId, "banana", Usd, CreatedAt),
            new Portfolio(userId, "Date", Usd, CreatedAt),
            new Portfolio(userId, "Apple", Usd, CreatedAt),
            new Portfolio(userId, "cherry", Usd, CreatedAt));

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioQueries(db).GetByUserIdAsync(userId);

        // Assert
        Assert.Equal(new[] { "Apple", "banana", "cherry", "Date" }, actual.Select(summary => summary.Name).ToArray());
    }

    [Fact]
    public async Task GetByUserIdAsync_WhenUserHasNoPortfolios_ReturnsEmptyList()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        await SaveAsync(NewUser(userId));

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioQueries(db).GetByUserIdAsync(userId);

        // Assert
        Assert.Empty(actual);
    }

    #endregion

    #region Queries GetDetailsAsync

    [Fact]
    public async Task GetDetailsAsync_ForTheOwner_ReturnsIdNameCurrencyAndCreatedAt()
    {
        // Arrange
        Guid userId = Guid.CreateVersion7();
        var portfolio = new Portfolio(userId, "Retirement", Usd, CreatedAt);
        await SaveAsync(NewUser(userId), portfolio);

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioQueries(db).GetDetailsAsync(userId, portfolio.PortfolioId);

        // Assert
        Assert.NotNull(actual);
        Assert.Equal(portfolio.PortfolioId, actual.Id);
        Assert.Equal("Retirement", actual.Name);
        Assert.Equal(Usd, actual.Currency);
        Assert.Equal(CreatedAt, actual.CreatedAtUtc);
        Assert.Equal(TimeSpan.Zero, actual.CreatedAtUtc.Offset); // DateTimeOffset equality ignores the offset
    }

    [Fact]
    public async Task GetDetailsAsync_WithADeposit_ReturnsItsDateTypeAndAmount()
    {
        // Arrange
        var portfolio = await SaveAPortfolioWithDepositsAsync((1500.50m, Dec1));

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioQueries(db).GetDetailsAsync(portfolio.UserId, portfolio.PortfolioId);

        // Assert
        Assert.NotNull(actual);
        var transaction = Assert.Single(actual.Transactions);
        Assert.Equal(new PortfolioTransactionSummary(Dec1, PortfolioTransactionType.Deposit, 1500.50m), transaction);
    }

    [Fact]
    public async Task GetDetailsAsync_SortsTransactionsNewestFirstAndSameDayOnesByLastRecorded()
    {
        // Arrange: recorded in the order of their amounts, four on one day and the last one backdated. The date alone
        // can't order the four, and the sequence alone would put the backdated one on top.
        var portfolio = await SaveAPortfolioWithDepositsAsync(
            (100m, Dec5), (200m, Dec5), (300m, Dec5), (400m, Dec5), (500m, Dec8), (600m, Dec1));

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioQueries(db).GetDetailsAsync(portfolio.UserId, portfolio.PortfolioId);

        // Assert: the exact reverse of the order a replay applies them in
        Assert.NotNull(actual);
        Assert.Equal([500m, 400m, 300m, 200m, 100m, 600m], actual.Transactions.Select(x => x.Amount));
    }

    [Fact]
    public async Task GetDetailsAsync_ReturnsOnlyThatPortfoliosTransactions()
    {
        // Arrange: both portfolios belong to the same user, so the owner can't tell their deposits apart
        Guid userId = Guid.CreateVersion7();
        var retirement = new Portfolio(userId, "Retirement", Usd, CreatedAt);
        var brokerage = new Portfolio(userId, "Brokerage", Usd, CreatedAt);
        retirement.RecordDeposit(new Money(100m, Usd), Dec1, CreatedAt);
        brokerage.RecordDeposit(new Money(200m, Usd), Dec1, CreatedAt);
        await SaveAsync(NewUser(userId), retirement, brokerage);

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioQueries(db).GetDetailsAsync(userId, retirement.PortfolioId);

        // Assert
        Assert.NotNull(actual);
        Assert.Equal([100m], actual.Transactions.Select(x => x.Amount));
    }

    [Fact]
    public async Task GetDetailsAsync_ForAPortfolioWithNoTransactions_ReturnsAnEmptyList()
    {
        // Arrange: an inner join from the portfolio to its transactions would find no rows here, and the page would
        // answer 404 for a portfolio that exists
        var portfolio = await SaveAPortfolioWithDepositsAsync();

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioQueries(db).GetDetailsAsync(portfolio.UserId, portfolio.PortfolioId);

        // Assert
        Assert.NotNull(actual);
        Assert.Empty(actual.Transactions);
    }

    [Fact]
    public async Task GetDetailsAsync_ForAnotherUsersPortfolio_ReturnsNull()
    {
        // Arrange: the id exists, but asking as anyone other than its owner must look like an id that doesn't. It has
        // a deposit, so a query that forgot the owner would have something to return.
        Guid ownerId = Guid.CreateVersion7();
        Guid otherUserId = Guid.CreateVersion7();
        var ownersPortfolio = new Portfolio(ownerId, "Retirement", Usd, CreatedAt);
        ownersPortfolio.RecordDeposit(new Money(1500m, Usd), Dec1, CreatedAt);
        await SaveAsync(NewUser(ownerId), NewUser(otherUserId), ownersPortfolio);

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioQueries(db).GetDetailsAsync(otherUserId, ownersPortfolio.PortfolioId);

        // Assert
        Assert.Null(actual);
    }

    [Fact]
    public async Task GetDetailsAsync_WhenNoPortfolioHasTheId_ReturnsNull()
    {
        // Arrange: the user has a portfolio, just not this one
        Guid userId = Guid.CreateVersion7();
        await SaveAsync(NewUser(userId), new Portfolio(userId, "Retirement", Usd, CreatedAt));

        // Act
        await using var db = _fixture.CreateDbContext();
        var actual = await new PortfolioQueries(db).GetDetailsAsync(userId, Guid.CreateVersion7());

        // Assert
        Assert.Null(actual);
    }

    [Fact]
    public async Task GetDetailsAsync_WithACanceledToken_ThrowsOperationCanceledException()
    {
        // Arrange: canceled before the call, so the query only succeeds if the token never reaches EF Core
        Guid userId = Guid.CreateVersion7();
        var portfolio = new Portfolio(userId, "Retirement", Usd, CreatedAt);
        await SaveAsync(NewUser(userId), portfolio);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await using var db = _fixture.CreateDbContext();

        // Act
        var act = () => new PortfolioQueries(db).GetDetailsAsync(userId, portfolio.PortfolioId, cts.Token);

        // Assert: ThrowsAny, because the provider may throw TaskCanceledException, a subclass
        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
    }

    [Fact]
    public async Task GetDetailsAsync_RunsEveryQueryWithTheCallersToken()
    {
        // Arrange: a canceled token stops at the first query, so the test above can't notice a later one that runs
        // without it. Here nothing is canceled, and the recorder notes the token of each query instead.
        var portfolio = await SaveAPortfolioWithDepositsAsync((100m, Dec1));
        using var cts = new CancellationTokenSource();
        var recorder = new QueryTokenRecorder();
        await using var db = _fixture.CreateDbContext(recorder);

        // Act
        await new PortfolioQueries(db).GetDetailsAsync(portfolio.UserId, portfolio.PortfolioId, cts.Token);

        // Assert
        Assert.NotEmpty(recorder.Tokens);
        Assert.All(recorder.Tokens, token => Assert.Equal(cts.Token, token));
    }

    #endregion

    #region Helpers

    /// <summary>Adds the entities through one new context and saves them together.</summary>
    private async Task SaveAsync(params object[] entities)
    {
        await using var db = _fixture.CreateDbContext();
        db.AddRange(entities);
        await db.SaveChangesAsync();
    }

    /// <summary>Saves a new user's portfolio with these deposits, recorded in the order given.</summary>
    private async Task<Portfolio> SaveAPortfolioWithDepositsAsync(params (decimal Amount, DateOnly Date)[] deposits)
    {
        Guid userId = Guid.CreateVersion7();
        var portfolio = new Portfolio(userId, "Retirement", Usd, CreatedAt);
        foreach (var (amount, date) in deposits)
        {
            portfolio.RecordDeposit(new Money(amount, Usd), date, CreatedAt);
        }

        await SaveAsync(NewUser(userId), portfolio);
        return portfolio;
    }

    private static ApplicationUser NewUser(Guid id) => new()
    {
        Id = id,
        UserName = $"user-{id:N}",
        NormalizedUserName = $"USER-{id:N}".ToUpperInvariant()
    };

    /// <summary>Notes the cancellation token each query runs with; a synchronous query has none.</summary>
    private sealed class QueryTokenRecorder : DbCommandInterceptor
    {
        public List<CancellationToken> Tokens { get; } = [];

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Tokens.Add(CancellationToken.None);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Tokens.Add(cancellationToken);
            return ValueTask.FromResult(result);
        }
    }

    #endregion
}
