using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Infrastructure.Caching;
using StockMarket.Infrastructure.Persistence;
using StockMarket.Infrastructure.Persistence.Queries;
using StockMarket.Infrastructure.Persistence.Repositories;
using StockMarket.Infrastructure.StockMarketData.Alpaca;
using StockMarket.Infrastructure.StockMarketData.Alpaca.Providers;
using StockMarket.Infrastructure.StockMarketData.Finnhub;
using StockMarket.Infrastructure.StockMarketData.Finnhub.Providers;
using System.Net;

namespace StockMarket.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // SQL Server / EF Core
        services.AddDbContext<ApplicationDbContext>(options => // Defaults to Scoped
        {
            options.UseSqlServer(
                configuration.GetConnectionString(
                    "DefaultConnection"));
        });

        // Persistence
        services.AddScoped<IUnitOfWork>(
            sp => sp.GetRequiredService<ApplicationDbContext>());

        services.AddScoped<IStockCatalogRepository, StockCatalogRepository>();
        services.AddScoped<IWatchlistRepository, WatchlistRepository>();
        services.AddScoped<IWatchlistQueries, WatchlistQueries>();
        services.AddScoped<IPortfolioRepository, PortfolioRepository>();
        services.AddScoped<IPortfolioQueries, PortfolioQueries>();

        // Caching
        services.AddMemoryCache();


        //// Finnhub
        // Configuration
        services.AddOptions<FinnhubOptions>()
            .Bind(configuration.GetSection(FinnhubOptions.SectionName))
            .Validate(x => !string.IsNullOrWhiteSpace(x.ApiKey), "Finnhub API key is required.")
            .Validate(x => IsBaseUrl(x.BaseUrl), BaseUrlMessage(FinnhubOptions.SectionName))
            .ValidateOnStart();
        // HTTP client
        services.AddHttpClient<FinnhubClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<FinnhubOptions>>().Value;

            client.BaseAddress = new Uri(options.BaseUrl);
            client.DefaultRequestHeaders.Add("X-Finnhub-Token", options.ApiKey);
        })
        .AddStandardResilienceHandler(ConfigureMarketDataResilience);
        // Symbol catalog: warm up in the background and cache for six hours, so lookups are dictionary reads and cost no API calls.
        services
            .AddSingleton<FinnhubSymbolCatalog>()
            .AddHostedService<FinnhubSymbolCatalogWarmUp>();
        // Provider implementations
        services.AddScoped<IStockSearchProvider, FinnhubStockSearchProvider>();
        services.AddScoped<ICompanyProfileProvider, FinnhubCompanyProfileProvider>();
        services.AddScoped<IQuoteProvider, FinnhubQuoteProvider>();
        services.AddScoped<IStockListingMetadataProvider, FinnhubStockListingMetadataProvider>();
        // Caching decorators (Scrutor) wrap the registrations above
        services.Decorate<IStockSearchProvider, CachedStockSearchProvider>();
        services.Decorate<ICompanyProfileProvider, CachedCompanyProfileProvider>();
        services.Decorate<IQuoteProvider, CachedQuoteProvider>();

        // The system clock; tests swap in a fixed one (the Alpaca provider trims ranges against "now").
        services.TryAddSingleton(TimeProvider.System);

        //// Alpaca
        // Configuration
        services.AddOptions<AlpacaOptions>()
            .Bind(configuration.GetSection(AlpacaOptions.SectionName))
            .Validate(x =>
                !string.IsNullOrWhiteSpace(x.ApiKey) &&
                !string.IsNullOrWhiteSpace(x.ApiSecret),
                "Alpaca credentials are required.")
            .Validate(x => IsBaseUrl(x.BaseUrl), BaseUrlMessage(AlpacaOptions.SectionName))
            .ValidateOnStart();
        // HTTP client
        services.AddHttpClient<AlpacaClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<AlpacaOptions>>().Value;

            client.BaseAddress = new Uri(options.BaseUrl);
            client.DefaultRequestHeaders.Add("APCA-API-KEY-ID", options.ApiKey);
            client.DefaultRequestHeaders.Add("APCA-API-SECRET-KEY", options.ApiSecret);
        })
        .AddStandardResilienceHandler(ConfigureMarketDataResilience);
        // Provider implementations
        services.AddScoped<IHistoricalPriceProvider, AlpacaHistoricalPriceProvider>();


        return services;
    }

    // Without a trailing slash HttpClient drops the base address's last segment when it resolves
    // a relative path: "https://finnhub.io/api/v1" + "search" becomes "https://finnhub.io/api/search".
    private static bool IsBaseUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out _) && value.EndsWith('/');

    private static string BaseUrlMessage(string section) =>
        $"{section}:BaseUrl must be an absolute URL ending in '/'.";

    private static void ConfigureMarketDataResilience(HttpStandardResilienceOptions options)
    {
        options.Retry.MaxRetryAttempts = 2;

        // Don't retry 429s: against a per-minute quota, a retry only spends more of it.
        options.Retry.ShouldHandle = args => ValueTask.FromResult(
            args.Outcome.Result?.StatusCode != HttpStatusCode.TooManyRequests &&
            HttpClientResiliencePredicates.IsTransient(args.Outcome));
    }
}
