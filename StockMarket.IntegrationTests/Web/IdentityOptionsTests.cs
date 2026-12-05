using FluentAssertions;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StockMarket.IntegrationTests.Fixtures;

namespace StockMarket.IntegrationTests.Web;

/// <summary>
/// Pins the Identity configuration in Program.cs, read from the real app's container. No database is needed.
/// </summary>
public sealed class IdentityOptionsTests : IClassFixture<StockMarketWebFactory>
{
    private readonly StockMarketWebFactory _factory;

    public IdentityOptionsTests(StockMarketWebFactory factory)
    {
        _factory = factory;
    }

    private IdentityOptions Identity => _factory.Services.GetRequiredService<IOptions<IdentityOptions>>().Value;

    [Fact]
    public void Password_RequiredLength_IsFifteen()
    {
        // Act
        var requiredLength = Identity.Password.RequiredLength;

        // Assert
        requiredLength.Should().Be(15);
    }

    [Fact]
    public void Password_CharacterClassRules_AreOff()
    {
        // Act
        var password = Identity.Password;

        // Assert
        password.RequireDigit.Should().BeFalse();
        password.RequireLowercase.Should().BeFalse();
        password.RequireUppercase.Should().BeFalse();
        password.RequireNonAlphanumeric.Should().BeFalse();
    }

    [Fact]
    public void Lockout_Defaults_LockForFiveMinutesAfterFiveFailures()
    {
        // Act
        var lockout = Identity.Lockout;

        // Assert
        lockout.MaxFailedAccessAttempts.Should().Be(5);
        lockout.DefaultLockoutTimeSpan.Should().Be(TimeSpan.FromMinutes(5));
        lockout.AllowedForNewUsers.Should().BeTrue();
    }

    [Fact]
    public void SignIn_ConfirmedAccount_IsNotRequired()
    {
        // Act
        var signIn = Identity.SignIn;

        // Assert: email confirmation is off (decision log)
        signIn.RequireConfirmedAccount.Should().BeFalse();
        signIn.RequireConfirmedEmail.Should().BeFalse();
    }

    [Fact]
    public void ApplicationCookie_LoginPath_IsTheAccountRoute()
    {
        // Act
        var cookie = _factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);

        // Assert: compare the string, because PathString equality ignores case and the default is "/Account/Login"
        cookie.LoginPath.Value.Should().Be("/account/login");
    }
}
