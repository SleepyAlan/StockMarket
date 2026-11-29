namespace StockMarket.Web;

public static class DependencyInjection
{
    public static IServiceCollection AddWebServices(
        this IServiceCollection services,
        IWebHostEnvironment environment)
    {
        services.AddControllersWithViews();

        return services;
    }
}
