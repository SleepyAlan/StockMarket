using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;

namespace StockMarket.IntegrationTests.Helpers;

/// <summary>
/// Registers, logs in and logs out through the real account forms. Clients from the factory keep cookies, so after
/// a successful <see cref="RegisterAsync"/> or <see cref="LogInAsync"/> the client is signed in.
/// </summary>
public static class AccountSession
{
    /// <summary>A password that meets the 15-character policy.</summary>
    public const string Password = "correct horse battery staple";

    /// <summary>A unique address, so tests that share one database never collide.</summary>
    public static string NewEmail() => $"user-{Guid.NewGuid():N}@example.test";

    /// <summary>A client that keeps cookies but doesn't follow redirects, so tests can check the 302 and its Location.</summary>
    public static HttpClient CreateBrowser(this WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    /// <summary>Submits the register form. <paramref name="confirmPassword"/> defaults to the password.</summary>
    public static Task<HttpResponseMessage> RegisterAsync(
        this HttpClient client,
        string email,
        string password = Password,
        string? confirmPassword = null,
        string? returnUrl = null) =>
        client.SubmitAsync("/account/register", "/account/register", new Dictionary<string, string?>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = confirmPassword ?? password,
            ["ReturnUrl"] = returnUrl
        });

    /// <summary>Submits the login form.</summary>
    public static Task<HttpResponseMessage> LogInAsync(
        this HttpClient client,
        string email,
        string password = Password,
        bool rememberMe = false,
        string? returnUrl = null) =>
        client.SubmitAsync("/account/login", "/account/login", new Dictionary<string, string?>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["RememberMe"] = rememberMe ? "true" : "false",
            ["ReturnUrl"] = returnUrl
        });

    /// <summary>Logs out with the antiforgery token from the navbar's logout form on the home page.</summary>
    public static Task<HttpResponseMessage> LogOutAsync(this HttpClient client) =>
        client.SubmitAsync("/", "/account/logout", new Dictionary<string, string?>());

    /// <summary>
    /// Registers a new account on a throwaway client and returns its email, so the caller's own clients stay signed out.
    /// </summary>
    public static async Task<string> CreateUserAsync(this WebApplicationFactory<Program> factory, string password = Password)
    {
        using var client = factory.CreateBrowser();
        var email = NewEmail();

        var response = await client.RegisterAsync(email, password);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect, "creating the test account should succeed");
        return email;
    }
}
