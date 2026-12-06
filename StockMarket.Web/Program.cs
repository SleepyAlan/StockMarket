using Microsoft.AspNetCore.Identity;
using Serilog;
using StockMarket.Application;
using StockMarket.Infrastructure;
using StockMarket.Infrastructure.Identity;
using StockMarket.Infrastructure.Persistence;
using StockMarket.Web;

var builder = WebApplication.CreateBuilder(args);
var isTesting = builder.Environment.IsEnvironment("Testing");

if (!isTesting)
{
    Log.Logger = new LoggerConfiguration()
        .WriteTo.Console()
        .CreateBootstrapLogger();
}

try
{
    Log.Information("Starting web application.");

    // Serilog service
    builder.Services.AddSerilog((services, config) =>
    {
        config.ReadFrom
            .Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext();
    });

    // Presentation, Application & Infrastructure services
    builder.Services.AddWebServices(builder.Environment);
    builder.Services.AddApplicationServices();
    builder.Services.AddInfrastructure(builder.Configuration);

    // Identity
    builder.Services
        .AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
        {
            // Length over complexity (NIST SP 800-63B-4): at least 15 characters when a password is the only
            // factor, and no character-class rules. The register page's hint reads RequiredLength from here.
            options.Password.RequireLowercase = false;
            options.Password.RequireUppercase = false;
            options.Password.RequireDigit = false;
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequiredLength = 15;
            options.Password.RequiredUniqueChars = 1;

            // Identity's defaults, written out: five wrong passwords in a row lock the account for five minutes.
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.AllowedForNewUsers = true;

            // Email confirmation is off (decision log), so a new account can sign in straight away.
            options.SignIn.RequireConfirmedEmail = false;
            options.SignIn.RequireConfirmedAccount = false;

            options.User.RequireUniqueEmail = true;
        })
        .AddEntityFrameworkStores<ApplicationDbContext>()
        .AddDefaultTokenProviders();
    // After AddIdentity, which sets LoginPath to "/Account/Login" itself: option setups run in registration
    // order. Signed-out visitors to [Authorize] pages are sent here with ?ReturnUrl=.
    builder.Services.ConfigureApplicationCookie(options =>
    {
        options.LoginPath = "/account/login";
    });

    var app = builder.Build();

    app.UseSerilogRequestLogging();

    if (app.Environment.IsDevelopment() || isTesting)
    {
        app.UseDeveloperExceptionPage();
    }
    else
    {
        app.UseExceptionHandler("/error");
        app.UseHsts();
    }

    app.UseStatusCodePagesWithReExecute("/error/{0}");

    app.UseHttpsRedirection();
    app.UseRouting();

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapStaticAssets();

    app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
        .WithStaticAssets();


    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Host terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}