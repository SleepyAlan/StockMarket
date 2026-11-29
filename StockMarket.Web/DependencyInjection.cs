using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Web.Services;

namespace StockMarket.Web;

public static class DependencyInjection
{
    public static IServiceCollection AddWebServices(
        this IServiceCollection services,
        IWebHostEnvironment environment)
    {
        services.AddControllersWithViews(options =>
        {
            // Every POST/PUT/PATCH/DELETE action needs a valid antiforgery token
            // unless it opts out explicitly with [IgnoreAntiforgeryToken].
            options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
        });

        services.AddHttpContextAccessor(); // Current Authenticated user.
        services.AddScoped<ICurrentUserService, HttpContextCurrentUserService>();

        return services;
    }
}
