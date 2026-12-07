using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.Persistence;
using StockMarket.IntegrationTests.Fixtures;
using StockMarket.IntegrationTests.Helpers;
using StockMarket.Web.Presentation;
using System.Net;
using System.Text.RegularExpressions;

namespace StockMarket.IntegrationTests.Web;

/// <summary>
/// The watchlist pages through the whole pipeline: the sign-in redirect, the create form with its antiforgery token,
/// validation, SQL Server's unique index and collation, one account never seeing another's watchlists, and a watchlist
/// that still opens when market data is down. Every test registers its own accounts, so no test depends on another.
/// </summary>
[Collection(DatabaseWebCollection.Name)]
public sealed class WatchlistPagesTests
{
    private const string WatchlistsUrl = "/watchlists";

    private const string EmptyState = "You don't have any watchlists yet.";
    private const string NameRequired = "Enter a name for the watchlist.";
    private const string NameTooLong = "Keep watchlist names to 100 characters or fewer.";
    private const string NameTaken = "You already have a watchlist with this name.";

    private readonly DatabaseWebFactory _factory;

    public WatchlistPagesTests(DatabaseWebFactory factory)
    {
        _factory = factory;
        _factory.ResetFakes();
    }

    #region Signed out

    [Fact]
    public async Task Index_WhenSignedOut_RedirectsToLoginWithReturnUrl()
    {
        // Arrange
        var browser = _factory.CreateBrowser();

        // Act
        var response = await browser.GetAsync(WatchlistsUrl);

        // Assert: [Authorize] challenges, and the cookie handler sends the visitor to its LoginPath
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        PathAndQuery(response).Should().Be("/account/login?ReturnUrl=%2Fwatchlists");
    }

    [Fact]
    public async Task Index_AfterLoggingInFromTheRedirect_ComesBackToWatchlists()
    {
        // Arrange
        var email = await _factory.CreateUserAsync();
        var browser = _factory.CreateBrowser();
        var loginUrl = PathAndQuery(await browser.GetAsync(WatchlistsUrl));

        // Act: post the login form as a browser would, with the return URL from its hidden field
        var loginPage = await (await browser.GetAsync(loginUrl)).ReadPageAsync();
        var response = await browser.SubmitAsync(loginUrl, "/account/login", new Dictionary<string, string?>
        {
            ["Email"] = email,
            ["Password"] = AccountSession.Password,
            ["RememberMe"] = "false",
            ["ReturnUrl"] = WatchlistsUrl
        });

        // Assert
        Regex.Match(loginPage, "<input[^>]*name=\"ReturnUrl\"[^>]*>").Value.Should().Contain($"value=\"{WatchlistsUrl}\"");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(WatchlistsUrl);
        (await browser.GetAsync(WatchlistsUrl)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Create_WhenSignedOut_RedirectsToLogin()
    {
        // Arrange
        var browser = _factory.CreateBrowser();

        // Act: no token either; authorization runs before MVC's antiforgery filter, so this is a redirect, not a 400
        var response = await browser.PostWithoutTokenAsync(WatchlistsUrl, Fields("Dividend stocks"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        PathAndQuery(response).Should().Be("/account/login?ReturnUrl=%2Fwatchlists");
    }

    #endregion

    #region Index

    [Fact]
    public async Task Index_ForANewAccount_ShowsTheEmptyState()
    {
        // Arrange
        var browser = await SignedInBrowserAsync();

        // Act
        var page = await ReadWatchlistsPageAsync(browser);

        // Assert
        page.Should().Contain(EmptyState);
        ListedWatchlists(page).Should().BeEmpty();
    }

    [Fact]
    public async Task Index_OnAVisit_DoesNotFocusTheNameField()
    {
        // Arrange
        var browser = await SignedInBrowserAsync();

        // Act
        var page = await ReadWatchlistsPageAsync(browser);

        // Assert: focusing it on every visit would open the keyboard on phones
        NameInput(page).Should().NotContain("autofocus");
    }

    [Fact]
    public async Task Index_NameField_StopsAtTheMaximumLength()
    {
        // Arrange
        var browser = await SignedInBrowserAsync();

        // Act
        var page = await ReadWatchlistsPageAsync(browser);

        // Assert: the input tag helper writes maxlength from the input's [StringLength]
        NameInput(page).Should().Contain("maxlength=\"100\"");
    }

    [Fact]
    public async Task Index_ListsWatchlistsAToZIgnoringCase()
    {
        // Arrange: in ordinal order these would come out Banana, Cherry, apple
        var browser = await SignedInBrowserAsync();
        foreach (var name in new[] { "Banana list", "apple list", "Cherry list" })
        {
            await CreateAndExpectRedirectAsync(browser, name);
        }

        // Act
        var page = await ReadWatchlistsPageAsync(browser);

        // Assert
        ListedWatchlists(page).Should().Equal("apple list No stocks", "Banana list No stocks", "Cherry list No stocks");
    }

    [Fact]
    public async Task Index_ShowsOnlyTheSignedInUsersWatchlists()
    {
        // Arrange
        var alice = await SignedInBrowserAsync();
        var bob = await SignedInBrowserAsync();
        var alicesName = $"Alice's list {Guid.NewGuid():N}";
        await CreateAndExpectRedirectAsync(alice, alicesName);

        // Act
        var bobsPage = await ReadWatchlistsPageAsync(bob);

        // Assert
        bobsPage.Should().NotContain(alicesName);
        ListedWatchlists(bobsPage).Should().BeEmpty();
    }

    #endregion

    #region Create

    [Fact]
    public async Task Create_WithValidName_RedirectsToTheListWithAnAlertAndTheNewRow()
    {
        // Arrange
        var browser = await SignedInBrowserAsync();

        // Act
        var response = await CreateWatchlistAsync(browser, "Dividend stocks");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(WatchlistsUrl);
        var page = await ReadWatchlistsPageAsync(browser);
        page.Should().Contain("Watchlist “Dividend stocks” created.");
        ListedWatchlists(page).Should().Equal("Dividend stocks No stocks");
    }

    [Fact]
    public async Task Create_WithSurroundingSpaces_StoresTheTrimmedName()
    {
        // Arrange
        var browser = await SignedInBrowserAsync();

        // Act
        await CreateAndExpectRedirectAsync(browser, "   Dividend stocks   ");

        // Assert: the alert and the row both show the name without the spaces
        var page = await ReadWatchlistsPageAsync(browser);
        page.Should().Contain("Watchlist “Dividend stocks” created.");
        page.Should().Contain(">Dividend stocks</span>");
    }

    [Theory]
    [InlineData("Dividend stocks")]
    [InlineData("DIVIDEND STOCKS")]
    [InlineData("  Dividend stocks  ")]
    public async Task Create_WithANameAlreadyInUse_ShowsFieldErrorAndKeepsOneRow(string secondName)
    {
        // Arrange: another letter case matches through SQL Server's case-insensitive collation, which the unique
        // index uses too
        var browser = await SignedInBrowserAsync();
        await CreateAndExpectRedirectAsync(browser, "Dividend stocks");

        // Act
        var response = await CreateWatchlistAsync(browser, secondName);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.ReadPageAsync();
        HtmlForms.FieldError(page, "Name").Should().Be(NameTaken);
        ListedWatchlists(page).Should().Equal("Dividend stocks No stocks");
    }

    [Fact]
    public async Task Create_WithANameAnotherAccountUses_Succeeds()
    {
        // Arrange: names are unique per account, not across accounts
        var alice = await SignedInBrowserAsync();
        var bob = await SignedInBrowserAsync();
        await CreateAndExpectRedirectAsync(alice, "Dividend stocks");

        // Act
        var response = await CreateWatchlistAsync(bob, "Dividend stocks");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        ListedWatchlists(await ReadWatchlistsPageAsync(bob)).Should().Equal("Dividend stocks No stocks");
    }

    [Fact]
    public async Task Create_WithBlankName_ShowsRequiredMessageAndFocusesTheField()
    {
        // Arrange
        var browser = await SignedInBrowserAsync();

        // Act
        var response = await CreateWatchlistAsync(browser, "   ");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.ReadPageAsync();
        HtmlForms.FieldError(page, "Name").Should().Be(NameRequired);
        NameInput(page).Should().Contain("autofocus").And.Contain("aria-invalid=\"true\"");
        ListedWatchlists(page).Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WithNameAtMaximumLength_Succeeds()
    {
        // Arrange: 100 characters must fit the nvarchar(100) column
        var browser = await SignedInBrowserAsync();
        var name = new string('a', 100);

        // Act
        var response = await CreateWatchlistAsync(browser, name);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        ListedWatchlists(await ReadWatchlistsPageAsync(browser)).Should().Equal($"{name} No stocks");
    }

    [Fact]
    public async Task Create_WithNameOverMaximumLength_ShowsLengthMessage()
    {
        // Arrange: posted directly, as a client that ignores maxlength would
        var browser = await SignedInBrowserAsync();

        // Act
        var response = await CreateWatchlistAsync(browser, new string('a', 101));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        HtmlForms.FieldError(await response.ReadPageAsync(), "Name").Should().Be(NameTooLong);
    }

    [Fact]
    public async Task Create_WithoutAntiforgeryToken_Returns400AndCreatesNothing()
    {
        // Arrange
        var browser = await SignedInBrowserAsync();

        // Act: as a form on another site would post, with the visitor's cookie but no token
        var response = await browser.PostWithoutTokenAsync(WatchlistsUrl, Fields("Dividend stocks"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        ListedWatchlists(await ReadWatchlistsPageAsync(browser)).Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WithHtmlInTheName_ShowsItAsText()
    {
        // Arrange
        var browser = await SignedInBrowserAsync();

        // Act
        await CreateAndExpectRedirectAsync(browser, "<b>Bold</b> picks");

        // Assert: read raw, before decoding, so the encoding itself is what's checked (in the row and the alert)
        var raw = await (await browser.GetAsync(WatchlistsUrl)).Content.ReadAsStringAsync();
        raw.Should().Contain("&lt;b&gt;Bold&lt;/b&gt; picks");
        raw.Should().NotContain("<b>Bold</b>");
    }

    [Fact]
    public async Task Watchlists_AfterLoggingOutAndBackIn_AreStillThere()
    {
        // Arrange
        var browser = _factory.CreateBrowser();
        var email = AccountSession.NewEmail();
        (await browser.RegisterAsync(email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        await CreateAndExpectRedirectAsync(browser, "Dividend stocks");
        (await browser.LogOutAsync()).StatusCode.Should().Be(HttpStatusCode.Redirect);

        // Act
        (await browser.LogInAsync(email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var page = await ReadWatchlistsPageAsync(browser);

        // Assert
        ListedWatchlists(page).Should().Equal("Dividend stocks No stocks");
    }

    #endregion

    #region Watchlist page

    [Fact]
    public async Task Index_LinksEachRowToItsWatchlist()
    {
        // Arrange
        var browser = await SignedInBrowserAsync();
        await CreateAndExpectRedirectAsync(browser, "Dividend stocks");

        // Act
        var row = Rows(await ReadWatchlistsPageAsync(browser)).Single();
        var response = await browser.GetAsync(row.Href);

        // Assert
        row.Href.Should().MatchRegex("^/watchlists/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.ReadPageAsync()).Should().Contain("<title>Dividend stocks · StockMarket</title>");
    }

    [Fact]
    public async Task Details_ForAWatchlistWithNoStocks_ShowsTheEmptyStateAndASearchLink()
    {
        // Arrange
        var browser = await SignedInBrowserAsync();
        var id = await CreateWatchlistAndGetIdAsync(browser, "Dividend stocks");

        // Act
        var page = await ReadOkPageAsync(browser, $"/watchlists/{id}");

        // Assert
        page.Should().Contain("This watchlist has no stocks yet.");
        page.Should().Contain("href=\"/stocks\">Search stocks</a>");
        Rows(page).Should().BeEmpty();
    }

    [Fact]
    public async Task Details_ListsEachStockAToZWithItsLinkCompanyDateAndExchange()
    {
        // Arrange: B is added first; the page lists by symbol
        var browser = await SignedInBrowserAsync();
        var id = await CreateWatchlistAndGetIdAsync(browser, "Long-term holds");
        var suffix = UniqueSuffix();
        var added = await AddStocksAsync(id,
            ($"B{suffix}", "XNYS", "Beta Holdings"),
            ($"A{suffix}", "XNAS", "Alpha Industries"));

        // Act
        var page = await ReadOkPageAsync(browser, $"/watchlists/{id}");

        // Assert
        Rows(page).Should().Equal(
            ($"/stocks/XNAS/A{suffix}",
                $"A{suffix} Alpha Industries Added {MarketFormat.EasternDate(added[$"A{suffix}"])} Nasdaq"),
            ($"/stocks/XNYS/B{suffix}",
                $"B{suffix} Beta Holdings Added {MarketFormat.EasternDate(added[$"B{suffix}"])} NYSE"));
    }

    [Fact]
    public async Task Details_OfAnotherAccountsWatchlist_Returns404WithoutItsName()
    {
        // Arrange
        var alice = await SignedInBrowserAsync();
        var bob = await SignedInBrowserAsync();
        var alicesName = $"Alice's list {Guid.NewGuid():N}";
        var id = await CreateWatchlistAndGetIdAsync(alice, alicesName);

        // Act
        var response = await bob.GetAsync($"/watchlists/{id}");

        // Assert: the same answer as an id that doesn't exist, so guessing ids reveals nothing
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.ReadPageAsync()).Should().NotContain(alicesName);
    }

    [Theory]
    [InlineData("0193a8c4-5f1e-7b2a-9c3d-4e5f6a7b8c9d")] // well formed, but no watchlist has it
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("not-a-guid")] // never reaches the action: the route's guid constraint
    public async Task Details_WithAnIdThatMatchesNothing_Returns404(string id)
    {
        // Arrange
        var browser = await SignedInBrowserAsync();

        // Act
        var response = await browser.GetAsync($"/watchlists/{id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Details_WhenSignedOut_RedirectsToLoginAndComesBack()
    {
        // Arrange
        var email = await _factory.CreateUserAsync();
        var owner = _factory.CreateBrowser();
        (await owner.LogInAsync(email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var id = await CreateWatchlistAndGetIdAsync(owner, "Dividend stocks");
        var visitor = _factory.CreateBrowser();

        // Act
        var redirect = await visitor.GetAsync($"/watchlists/{id}");
        var login = await visitor.LogInAsync(email, returnUrl: $"/watchlists/{id}");

        // Assert
        PathAndQuery(redirect).Should().Be($"/account/login?ReturnUrl=%2Fwatchlists%2F{id}");
        login.Headers.Location!.OriginalString.Should().Be($"/watchlists/{id}");
        (await visitor.GetAsync($"/watchlists/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Details_WhenMarketDataIsDown_StillListsTheStocks()
    {
        // Arrange: the page reads only the database, so every provider failing changes nothing
        var browser = await SignedInBrowserAsync();
        var id = await CreateWatchlistAndGetIdAsync(browser, "Long-term holds");
        var symbol = $"A{UniqueSuffix()}";
        await AddStocksAsync(id, (symbol, "XNAS", "Alpha Industries"));
        FailAllMarketData();

        // Act
        var response = await browser.GetAsync($"/watchlists/{id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Rows(await response.ReadPageAsync()).Should().ContainSingle(row => row.Href == $"/stocks/XNAS/{symbol}");
    }

    #endregion

    #region Helpers

    private async Task<HttpClient> SignedInBrowserAsync()
    {
        var browser = _factory.CreateBrowser();
        var response = await browser.RegisterAsync(AccountSession.NewEmail());
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, "registering signs the new account in");
        return browser;
    }

    private static Task<HttpResponseMessage> CreateWatchlistAsync(HttpClient browser, string name) =>
        browser.SubmitAsync(WatchlistsUrl, WatchlistsUrl, Fields(name));

    private static async Task CreateAndExpectRedirectAsync(HttpClient browser, string name)
    {
        var response = await CreateWatchlistAsync(browser, name);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, $"creating \"{name}\" should succeed");
    }

    private static async Task<string> ReadWatchlistsPageAsync(HttpClient browser)
    {
        var response = await browser.GetAsync(WatchlistsUrl);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadPageAsync();
    }

    private static Dictionary<string, string?> Fields(string name) => new() { ["Name"] = name };

    /// <summary>
    /// The redirect's path and query. The login challenge's Location is absolute; the app's own redirects are relative.
    /// </summary>
    private static string PathAndQuery(HttpResponseMessage response)
    {
        var location = response.Headers.Location!;
        return location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
    }

    /// <summary>The name field's input tag.</summary>
    private static string NameInput(string page) => Regex.Match(page, "<input[^>]*id=\"Name\"[^>]*>").Value;

    /// <summary>The list's rows as text, tags removed and spaces collapsed: "Dividend stocks No stocks".</summary>
    private static List<string> ListedWatchlists(string page) => Rows(page).Select(row => row.Text).ToList();

    /// <summary>
    /// The link rows of a list group (watchlists on the list page, stocks on a watchlist's page): each row's link, and
    /// its text with tags removed and spaces collapsed.
    /// </summary>
    private static List<(string Href, string Text)> Rows(string page) =>
        Regex.Matches(page, "<a class=\"list-group-item[^\"]*\"([^>]*)>(.*?)</a>", RegexOptions.Singleline)
            .Select(row => (
                Href: Regex.Match(row.Groups[1].Value, "href=\"([^\"]*)\"").Groups[1].Value,
                Text: Regex.Replace(Regex.Replace(row.Groups[2].Value, "<[^>]*>", " "), @"\s+", " ").Trim()))
            .ToList();

    private static async Task<string> ReadOkPageAsync(HttpClient browser, string url)
    {
        var response = await browser.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadPageAsync();
    }

    /// <summary>Creates a watchlist through the form and reads its id from the list's link to it.</summary>
    private static async Task<Guid> CreateWatchlistAndGetIdAsync(HttpClient browser, string name)
    {
        await CreateAndExpectRedirectAsync(browser, name);
        var link = Rows(await ReadWatchlistsPageAsync(browser))
            .Single(candidate => candidate.Text.StartsWith(name + " ", StringComparison.Ordinal))
            .Href;
        return Guid.Parse(link["/watchlists/".Length..]);
    }

    /// <summary>
    /// Adds stocks to a watchlist straight through the app's database, until 5D.3 adds them through the page. Each gets
    /// its own company and listing. Returns when each was added, by symbol.
    /// </summary>
    private async Task<Dictionary<string, DateTimeOffset>> AddStocksAsync(
        Guid watchlistId, params (string Symbol, string Mic, string CompanyName)[] stocks)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var watchlist = await db.Watchlists.Include(w => w.Items).SingleAsync(w => w.WatchlistId == watchlistId);

        var added = new Dictionary<string, DateTimeOffset>();
        foreach (var (symbol, mic, companyName) in stocks)
        {
            var company = new Company(companyName, "US");
            var listing = new StockListing(
                company.CompanyId, new TickerSymbol(symbol), new ExchangeCode(mic), new CurrencyCode("USD"));
            db.Companies.Add(company);
            db.StockListings.Add(listing);
            watchlist.AddStock(listing.StockListingId);
            added[symbol] = watchlist.Items.Single(item => item.StockListingId == listing.StockListingId).AddedAtUtc;
        }

        await db.SaveChangesAsync();
        return added;
    }

    /// <summary>
    /// Six characters that make a made-up ticker unique: every test shares one database, and listings are unique per
    /// exchange and symbol.
    /// </summary>
    private static string UniqueSuffix() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    /// <summary>Every market-data fake fails. The constructor's ResetFakes clears this for the next test.</summary>
    private void FailAllMarketData()
    {
        var down = new MarketDataUnavailableException("Fake", MarketDataFailureReason.Unavailable, "Provider is down.");
        _factory.Search.Failure = down;
        _factory.Listings.Failure = down;
        _factory.Profiles.Failure = down;
        _factory.Quotes.Failure = down;
        _factory.History.Failure = down;
    }

    #endregion
}
