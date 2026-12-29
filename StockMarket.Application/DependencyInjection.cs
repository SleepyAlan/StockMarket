using Microsoft.Extensions.DependencyInjection;
using StockMarket.Application.Features.Stocks.GetHistoricalPrices;
using StockMarket.Application.Features.Stocks.GetStockDetails;
using StockMarket.Application.Features.Stocks.ResolveOrRegisterStockListing;
using StockMarket.Application.Features.Stocks.SearchStocks;
using StockMarket.Application.Features.Watchlists.AddStockToWatchlist;
using StockMarket.Application.Features.Watchlists.CreateWatchlist;
using StockMarket.Application.Features.Watchlists.GetWatchlists;
using StockMarket.Application.Features.Watchlists.GetWatchlistDetails;
using StockMarket.Application.Features.Watchlists.RemoveStockFromWatchlist;
using StockMarket.Application.Features.Watchlists.GetWatchlistMemberships;
using StockMarket.Application.Features.Portfolios.GetPortfolios;
using StockMarket.Application.Features.Portfolios.CreatePortfolio;
using StockMarket.Application.Features.Portfolios.GetPortfolioDetails;
using StockMarket.Application.Features.Portfolios.RecordDeposit;

namespace StockMarket.Application;

/// <summary>Registers the Application layer's services.</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers every use-case handler. They're scoped because several depend on scoped services: the ports over the
    /// request's DbContext and the current user.
    /// </summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services // Queries
            .AddScoped<SearchStocksHandler>()
            .AddScoped<GetStockDetailsHandler>()
            .AddScoped<GetHistoricalPricesHandler>()
            .AddScoped<GetWatchlistsHandler>()
            .AddScoped<GetWatchlistDetailsHandler>()
            .AddScoped<GetWatchlistMembershipsHandler>()
            .AddScoped<GetPortfoliosHandler>()
            .AddScoped<GetPortfolioDetailsHandler>();

        services // Commands
            .AddScoped<CreateWatchlistHandler>()
            .AddScoped<CreatePortfolioHandler>()
            .AddScoped<AddStockToWatchlistHandler>()
            .AddScoped<RemoveStockFromWatchlistHandler>()
            .AddScoped<RecordDepositHandler>();
        services.AddScoped<ResolveOrRegisterStockListingHandler>();

        return services;
    }
}
