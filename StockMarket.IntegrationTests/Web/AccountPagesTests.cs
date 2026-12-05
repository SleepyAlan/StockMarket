using FluentAssertions;
using StockMarket.IntegrationTests.Fixtures;
using StockMarket.IntegrationTests.Helpers;
using System.Net;
using System.Text.RegularExpressions;

namespace StockMarket.IntegrationTests.Web;

/// <summary>
/// Registering, logging in and logging out through the whole pipeline: Identity on SQL Server, cookies, antiforgery
/// and redirects. Every test creates its own accounts, so no test depends on another.
/// </summary>
[Collection(DatabaseWebCollection.Name)]
public sealed class AccountPagesTests
{
    // Identity's sign-in cookie: ".AspNetCore." + IdentityConstants.ApplicationScheme.
    private const string AuthCookieName = ".AspNetCore.Identity.Application";
    private const string WrongPassword = "not the right password";

    private const string AccountCreated = "Account created. You're logged in.";
    private const string LoggedOut = "You've logged out.";
    private const string DuplicateEmail = "An account with this email already exists.";
    private const string PasswordTooShort = "Passwords must be at least 15 characters.";
    private const string ConfirmYourPassword = "Confirm your password.";
    private const string PasswordsDontMatch = "The passwords don't match.";
    private const string IncorrectCredentials = "The email or password is incorrect.";
    private const string LockedOut = "Too many failed attempts. Try again in a few minutes.";

    private readonly DatabaseWebFactory _factory;

    public AccountPagesTests(DatabaseWebFactory factory)
    {
        _factory = factory;
        _factory.ResetFakes();
    }

    #region Register

    [Fact]
    public async Task Register_WithValidInput_SignsInRedirectsHomeAndConfirms()
    {
        // Arrange
        var client = _factory.CreateBrowser();
        var email = AccountSession.NewEmail();

        // Act
        var response = await client.RegisterAsync(email);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/");
        var home = await HomePageAsync(client);
        home.Should().Contain($"title=\"{email}\""); // the navbar's account menu
        home.Should().Contain(AccountCreated);
    }

    [Fact]
    public async Task Register_WithLocalReturnUrl_RedirectsToIt()
    {
        // Arrange
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.RegisterAsync(AccountSession.NewEmail(), returnUrl: "/stocks/XNAS/AAPL");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/stocks/XNAS/AAPL");
    }

    [Fact]
    public async Task Register_WithExternalReturnUrl_RedirectsHome()
    {
        // Arrange
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.RegisterAsync(AccountSession.NewEmail(), returnUrl: "https://evil.example/");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/");
    }

    [Fact]
    public async Task Register_WithEmailTakenInAnotherLetterCase_ShowsDuplicateError()
    {
        // Arrange: Identity compares normalized (upper-case) user names
        var email = await _factory.CreateUserAsync();
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.RegisterAsync(email.ToUpperInvariant());

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        HtmlForms.FieldError(await response.ReadPageAsync(), "Email").Should().Be(DuplicateEmail);
    }

    [Fact]
    public async Task Register_WithShortPassword_ShowsIdentityLengthMessage()
    {
        // Arrange
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.RegisterAsync(AccountSession.NewEmail(), password: "too short");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        HtmlForms.FieldError(await response.ReadPageAsync(), "Password").Should().Be(PasswordTooShort);
    }

    [Fact]
    public async Task Register_WithPasswordError_HintKeepsOnlyTheTip()
    {
        // Arrange
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.RegisterAsync(AccountSession.NewEmail(), password: "too short");

        // Assert: the error already states the length, so the hint doesn't repeat it
        var page = await response.ReadPageAsync();
        page.Should().NotContain("At least 15 characters.");
        page.Should().Contain("Spaces are fine, so a short phrase works.");
    }

    [Fact]
    public async Task Register_Get_HintStatesTheConfiguredMinimum()
    {
        // Arrange
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.GetAsync("/account/register");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.ReadPageAsync()).Should().Contain("At least 15 characters.");
    }

    [Fact]
    public async Task Register_WithEmptyConfirmation_ShowsOnlyConfirmYourPassword()
    {
        // Arrange
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.RegisterAsync(AccountSession.NewEmail(), confirmPassword: "");

        // Assert: required checks run first, and the field shows only its first error
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        HtmlForms.FieldError(await response.ReadPageAsync(), "ConfirmPassword").Should().Be(ConfirmYourPassword);
    }

    [Fact]
    public async Task Register_WithDifferentConfirmation_ShowsMismatchMessage()
    {
        // Arrange
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.RegisterAsync(
            AccountSession.NewEmail(), confirmPassword: "a different pass phrase");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        HtmlForms.FieldError(await response.ReadPageAsync(), "ConfirmPassword").Should().Be(PasswordsDontMatch);
    }

    [Fact]
    public async Task Register_WithPaddedEmail_StoresItTrimmed()
    {
        // Arrange: phone keyboards often add a space after an autocompleted address
        var client = _factory.CreateBrowser();
        var email = AccountSession.NewEmail();

        // Act
        var response = await client.RegisterAsync($"  {email}  ");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await HomePageAsync(client)).Should().Contain($"title=\"{email}\"");
    }

    [Fact]
    public async Task Register_WithoutAntiforgeryToken_Returns400()
    {
        // Arrange
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.PostWithoutTokenAsync("/account/register", new Dictionary<string, string?>
        {
            ["Email"] = AccountSession.NewEmail(),
            ["Password"] = AccountSession.Password,
            ["ConfirmPassword"] = AccountSession.Password
        });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Register_WhenSignedIn_RedirectsToReturnUrl()
    {
        // Arrange
        var client = _factory.CreateBrowser();
        await client.RegisterAsync(AccountSession.NewEmail());

        // Act
        var response = await client.GetAsync("/account/register?returnUrl=%2Fstocks");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/stocks");
    }

    #endregion

    #region Log in

    [Fact]
    public async Task Login_WithValidCredentials_SignsInAndRedirectsToReturnUrl()
    {
        // Arrange
        var email = await _factory.CreateUserAsync();
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.LogInAsync(email, returnUrl: "/stocks/XNAS/AAPL");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/stocks/XNAS/AAPL");
        AuthCookie(response).Should().NotBeNull();
    }

    [Theory]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")] // browsers treat a backslash like a slash
    public async Task Login_WithUnsafeReturnUrl_RedirectsHome(string returnUrl)
    {
        // Arrange
        var email = await _factory.CreateUserAsync();
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.LogInAsync(email, returnUrl: returnUrl);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/");
    }

    [Fact]
    public async Task Login_WithWrongPassword_ShowsGenericErrorWithoutSigningIn()
    {
        // Arrange
        var email = await _factory.CreateUserAsync();
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.LogInAsync(email, WrongPassword);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.ReadPageAsync()).Should().Contain(IncorrectCredentials);
        AuthCookie(response).Should().BeNull();
    }

    [Fact]
    public async Task Login_WithUnknownEmail_ShowsTheSameGenericError()
    {
        // Arrange: the same message as a wrong password, so the form doesn't reveal which emails have accounts
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.LogInAsync(AccountSession.NewEmail());

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.ReadPageAsync()).Should().Contain(IncorrectCredentials);
    }

    [Fact]
    public async Task Login_WithEmptyFields_ShowsBothRequiredMessages()
    {
        // Arrange
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.LogInAsync(email: "", password: "");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.ReadPageAsync();
        HtmlForms.FieldError(page, "Email").Should().Be("Enter your email address.");
        HtmlForms.FieldError(page, "Password").Should().Be("Enter your password.");
    }

    [Fact]
    public async Task Login_OnTheFifthWrongPassword_ShowsLockoutMessage()
    {
        // Arrange: four failures leave the account open
        var email = await _factory.CreateUserAsync();
        var client = _factory.CreateBrowser();
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var failure = await client.LogInAsync(email, WrongPassword);
            (await failure.ReadPageAsync()).Should().Contain(IncorrectCredentials);
        }

        // Act
        var fifth = await client.LogInAsync(email, WrongPassword);

        // Assert
        (await fifth.ReadPageAsync()).Should().Contain(LockedOut);
    }

    [Fact]
    public async Task Login_WhileLockedOut_RefusesTheRightPassword()
    {
        // Arrange
        var email = await _factory.CreateUserAsync();
        var client = _factory.CreateBrowser();
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await client.LogInAsync(email, WrongPassword);
        }

        // Act
        var response = await client.LogInAsync(email);

        // Assert
        (await response.ReadPageAsync()).Should().Contain(LockedOut);
        AuthCookie(response).Should().BeNull();
    }

    [Fact]
    public async Task Login_WithRememberMe_IssuesPersistentCookie()
    {
        // Arrange
        var email = await _factory.CreateUserAsync();
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.LogInAsync(email, rememberMe: true);

        // Assert: an expiry date makes the browser keep the cookie after it closes
        AuthCookie(response).Should().ContainEquivalentOf("expires=");
    }

    [Fact]
    public async Task Login_WithoutRememberMe_IssuesSessionCookie()
    {
        // Arrange
        var email = await _factory.CreateUserAsync();
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.LogInAsync(email, rememberMe: false);

        // Assert: no expiry date, so the browser drops the cookie when it closes
        AuthCookie(response).Should().NotBeNull().And.NotContainEquivalentOf("expires=");
    }

    [Fact]
    public async Task Login_WithoutAntiforgeryToken_Returns400()
    {
        // Arrange
        var email = await _factory.CreateUserAsync();
        var client = _factory.CreateBrowser();

        // Act
        var response = await client.PostWithoutTokenAsync("/account/login", new Dictionary<string, string?>
        {
            ["Email"] = email,
            ["Password"] = AccountSession.Password
        });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        AuthCookie(response).Should().BeNull();
    }

    [Fact]
    public async Task Login_WhenSignedIn_RedirectsHome()
    {
        // Arrange
        var client = _factory.CreateBrowser();
        await client.RegisterAsync(AccountSession.NewEmail());

        // Act
        var response = await client.GetAsync("/account/login");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/");
    }

    #endregion

    #region Log out

    [Fact]
    public async Task Logout_WhenSignedIn_SignsOutRedirectsHomeAndConfirms()
    {
        // Arrange
        var client = _factory.CreateBrowser();
        var email = AccountSession.NewEmail();
        await client.RegisterAsync(email);

        // Act
        var response = await client.LogOutAsync();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/");
        var home = await HomePageAsync(client);
        home.Should().Contain(LoggedOut);
        home.Should().NotContain($"title=\"{email}\"");
        home.Should().Contain("href=\"/account/login\"");
    }

    [Fact]
    public async Task Logout_WithoutAntiforgeryToken_Returns400AndStaysSignedIn()
    {
        // Arrange
        var client = _factory.CreateBrowser();
        var email = AccountSession.NewEmail();
        await client.RegisterAsync(email);

        // Act
        var response = await client.PostWithoutTokenAsync("/account/logout", new Dictionary<string, string?>());

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await HomePageAsync(client)).Should().Contain($"title=\"{email}\"");
    }

    #endregion

    #region Navbar when signed in

    [Fact]
    public async Task Navbar_WhenSignedIn_ShowsAccountMenusWithoutProfileOrLogIn()
    {
        // Arrange
        var client = _factory.CreateBrowser();
        var email = AccountSession.NewEmail();
        await client.RegisterAsync(email);

        // Act
        var home = await HomePageAsync(client);

        // Assert: the desktop dropdown and the phone menu each have a logout form
        home.Should().Contain($"title=\"{email}\"");
        home.Should().Contain("Logged in as");
        Occurrences(home, "action=\"/account/logout\"").Should().Be(2);
        home.Should().NotContainEquivalentOf("/account/profile");
        home.Should().NotContain("href=\"/account/login");
    }

    #endregion

    #region Helpers

    private static async Task<string> HomePageAsync(HttpClient client) =>
        await (await client.GetAsync("/")).ReadPageAsync();

    private static string? AuthCookie(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(cookie => cookie.StartsWith(AuthCookieName + "=", StringComparison.Ordinal))
            : null;

    private static int Occurrences(string text, string value) => Regex.Matches(text, Regex.Escape(value)).Count;

    #endregion
}
