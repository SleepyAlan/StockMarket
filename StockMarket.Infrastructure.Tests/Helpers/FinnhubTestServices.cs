using Microsoft.Extensions.DependencyInjection;
using StockMarket.Infrastructure.StockMarketData.Finnhub;

namespace StockMarket.Infrastructure.Tests.Helpers;

/// <summary>DI containers for code that opens its own scopes to reach Finnhub, as the symbol catalogue does.</summary>
public static class FinnhubTestServices
{
    /// <summary>
    /// A scope factory whose scopes each resolve a new <see cref="FinnhubClient"/> over <paramref name="handler"/>,
    /// the way <c>AddHttpClient&lt;FinnhubClient&gt;</c> hands out new typed clients over a pooled handler.
    /// </summary>
    public static IServiceScopeFactory ScopesWithFinnhubClient(HttpMessageHandler handler)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => new FinnhubClient(new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://finnhub.io/api/v1/")
        }));

        return services
            .BuildServiceProvider(validateScopes: true)
            .GetRequiredService<IServiceScopeFactory>();
    }
}
