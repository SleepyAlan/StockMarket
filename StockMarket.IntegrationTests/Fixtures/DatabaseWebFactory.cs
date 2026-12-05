using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace StockMarket.IntegrationTests.Fixtures;

/// <summary>
/// The app from <see cref="StockMarketWebFactory"/>, with the same market-data fakes, backed by a real SQL Server
/// in a container that is migrated once. For flows that store data, such as accounts and watchlists.
/// </summary>
/// <remarks>
/// Shared through <see cref="DatabaseWebCollection"/>, so every test class in the collection uses one container.
/// Tests stay independent through unique data (a new email per account) rather than by wiping tables.
/// </remarks>
public sealed class DatabaseWebFactory : StockMarketWebFactory, IAsyncLifetime
{
    private readonly SqlServerFixture _database = new();

    public async Task InitializeAsync()
    {
        await _database.InitializeAsync();

        await using var db = _database.CreateDbContext();
        await db.Database.MigrateAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        // Added after appsettings.json, so it wins. It's read when the first DbContext is created,
        // which is after InitializeAsync has started the container.
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = _database.ConnectionString
        }));
    }

    // Explicit, because WebApplicationFactory already has a public ValueTask DisposeAsync().
    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync(); // stop the app before its database goes away
        await _database.DisposeAsync();
    }
}
