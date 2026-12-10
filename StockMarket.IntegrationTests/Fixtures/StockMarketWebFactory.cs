using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.IntegrationTests.Fakes;

namespace StockMarket.IntegrationTests.Fixtures;

/// <summary>
/// Boots the real web app in memory (routing, model binding, Razor views, DI) with the market-data
/// providers swapped for in-memory fakes, so no test calls Finnhub or Alpaca.
/// Nothing here touches SQL Server: <see cref="DatabaseWebFactory"/> adds one for flows that store data,
/// and repository tests use <see cref="SqlServerFixture"/> directly.
/// </summary>
/// <remarks>Not sealed, so <see cref="DatabaseWebFactory"/> can reuse the fakes.</remarks>
public class StockMarketWebFactory : WebApplicationFactory<Program>
{
    public FakeStockSearchProvider Search { get; } = new();

    public FakeStockListingMetadataProvider Listings { get; } = new();

    public FakeCompanyProfileProvider Profiles { get; } = new();

    public FakeQuoteProvider Quotes { get; } = new();

    public FakeHistoricalPriceProvider History { get; } = new();

    /// <summary>Call at the start of each test: the fakes are shared by every test in the class.</summary>
    public void ResetFakes()
    {
        Search.Results = [];
        Search.Failure = null;
        Listings.Clear();
        Profiles.Clear();
        Quotes.Clear();
        History.Clear();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Program.cs skips the static Serilog bootstrap logger in this environment.
        builder.UseEnvironment("Testing");

        // Satisfy the API-key checks that run at startup; the fakes never use the keys. The symbol catalogue's
        // warm-up stays off, since it would download from the real Finnhub in the background.
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Finnhub:ApiKey"] = "test-key",
            ["Finnhub:WarmUpSymbolCatalog"] = "false",
            ["Alpaca:ApiKey"] = "test-key",
            ["Alpaca:ApiSecret"] = "test-secret"
        }));

        builder.ConfigureTestServices(services =>
        {
            // RemoveAll also drops the caching decorators, so every request reaches the fakes.
            services.RemoveAll<IStockSearchProvider>();
            services.RemoveAll<IStockListingMetadataProvider>();
            services.RemoveAll<ICompanyProfileProvider>();
            services.RemoveAll<IQuoteProvider>();
            services.RemoveAll<IHistoricalPriceProvider>();
            services.AddSingleton<IStockSearchProvider>(Search);
            services.AddSingleton<IStockListingMetadataProvider>(Listings);
            services.AddSingleton<ICompanyProfileProvider>(Profiles);
            services.AddSingleton<IQuoteProvider>(Quotes);
            services.AddSingleton<IHistoricalPriceProvider>(History);
        });
    }
}
