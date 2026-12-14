using FluentAssertions;
using StockMarket.IntegrationTests.Fixtures;
using StockMarket.IntegrationTests.Helpers;
using System.Net;
using System.Text.RegularExpressions;

namespace StockMarket.IntegrationTests.Web;

/// <summary>
/// The signed-out navbar: the Watchlists and Portfolios links, and the Log in and Register links that bring the
/// visitor back to the page they were on. No database: nobody signs in here (the signed-in navbar is covered in
/// <see cref="AccountPagesTests"/>).
/// </summary>
public sealed class NavbarTests : IClassFixture<StockMarketWebFactory>
{
    private readonly HttpClient _client;

    public NavbarTests(StockMarketWebFactory factory)
    {
        factory.ResetFakes();
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Navbar_OnAPage_LinksLogInAndRegisterBackToIt()
    {
        // Act
        var page = await (await _client.GetAsync("/stocks")).ReadPageAsync();

        // Assert
        page.Should().Contain("href=\"/account/login?returnUrl=%2Fstocks\"");
        page.Should().Contain("href=\"/account/register?returnUrl=%2Fstocks\"");
    }

    [Fact]
    public async Task Navbar_OnAPageWithAQuery_KeepsTheQueryInTheReturnUrl()
    {
        // Act: no search results needed; the fakes return none
        var page = await (await _client.GetAsync("/stocks?q=apple")).ReadPageAsync();

        // Assert
        page.Should().Contain("href=\"/account/login?returnUrl=%2Fstocks%3Fq%3Dapple\"");
    }

    [Fact]
    public async Task Navbar_OnTheHomePage_LinksLogInWithoutReturnUrl()
    {
        // Act
        var page = await (await _client.GetAsync("/")).ReadPageAsync();

        // Assert: home is where the visitor lands anyway
        page.Should().Contain("href=\"/account/login\"");
        page.Should().Contain("href=\"/account/register\"");
    }

    [Fact]
    public async Task Navbar_OnTheLoginPage_PassesItsReturnUrlAlong()
    {
        // Act
        var page = await (await _client.GetAsync("/account/login?returnUrl=%2Fstocks")).ReadPageAsync();

        // Assert: Register appears twice (the navbar and the page's own link), Log in once (the navbar)
        Occurrences(page, "href=\"/account/register?returnUrl=%2Fstocks\"").Should().Be(2);
        Occurrences(page, "href=\"/account/login?returnUrl=%2Fstocks\"").Should().Be(1);
    }

    [Fact]
    public async Task Navbar_OnTheErrorPage_LinksLogInWithoutReturnUrl()
    {
        // Act
        var response = await _client.GetAsync("/no-such-page");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.ReadPageAsync()).Should().Contain("href=\"/account/login\"");
    }

    [Fact]
    public async Task Navbar_WatchlistsLink_UsesTheLowercaseRoute()
    {
        // Act
        var page = await (await _client.GetAsync("/")).ReadPageAsync();

        // Assert: shown signed out too; the page sends visitors to log in and back
        page.Should().Contain("href=\"/watchlists\"");
    }

    [Fact]
    public async Task Navbar_PortfoliosLink_FollowsWatchlistsAndUsesTheLowercaseRoute()
    {
        // Act
        var page = await (await _client.GetAsync("/")).ReadPageAsync();

        // Assert: shown signed out too, like Watchlists, and after it
        var watchlists = page.IndexOf("href=\"/watchlists\"", StringComparison.Ordinal);
        var portfolios = page.IndexOf("href=\"/portfolios\"", StringComparison.Ordinal);
        watchlists.Should().BeGreaterThan(-1);
        portfolios.Should().BeGreaterThan(watchlists);
    }

    private static int Occurrences(string text, string value) => Regex.Matches(text, Regex.Escape(value)).Count;
}
