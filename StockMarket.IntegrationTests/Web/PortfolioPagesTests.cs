using FluentAssertions;
using StockMarket.IntegrationTests.Fixtures;
using StockMarket.IntegrationTests.Helpers;
using StockMarket.Web.Presentation;
using System.Net;
using System.Text.RegularExpressions;
using static StockMarket.IntegrationTests.Helpers.PortfolioPages;
using static StockMarket.IntegrationTests.Helpers.WatchlistPages;

namespace StockMarket.IntegrationTests.Web;

/// <summary>
/// The portfolio pages through the whole pipeline: the sign-in redirect, the create form with its antiforgery token,
/// validation, SQL Server's unique index and collation, each portfolio's own page with its transactions, and one
/// account never seeing or opening another's portfolios. Every test registers its own accounts, so no test depends on
/// another.
/// </summary>
[Collection(DatabaseWebCollection.Name)]
public sealed class PortfolioPagesTests
{
    private const string EmptyState = "You don't have any portfolios yet.";
    private const string NameRequired = "Enter a name for the portfolio.";
    private const string NameTooLong = "Keep portfolio names to 100 characters or fewer.";
    private const string NameTaken = "You already have a portfolio with this name.";
    private const string NoTransactions = "This portfolio has no transactions yet.";

    private readonly DatabaseWebFactory _factory;

    public PortfolioPagesTests(DatabaseWebFactory factory)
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
        var response = await browser.GetAsync(PortfoliosUrl);

        // Assert: [Authorize] challenges, and the cookie handler sends the visitor to its LoginPath
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        PathAndQuery(response).Should().Be("/account/login?ReturnUrl=%2Fportfolios");
    }

    [Fact]
    public async Task Create_WhenSignedOut_RedirectsToLogin()
    {
        // Arrange
        var browser = _factory.CreateBrowser();

        // Act: no token either; authorization runs before MVC's antiforgery filter, so this is a redirect, not a 400
        var response = await browser.PostWithoutTokenAsync(PortfoliosUrl, PortfolioFields("Retirement"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        PathAndQuery(response).Should().Be("/account/login?ReturnUrl=%2Fportfolios");
    }

    #endregion

    #region Index

    [Fact]
    public async Task Index_ForANewAccount_ShowsTheTitleIntroAndEmptyState()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var page = await ReadPortfoliosPageAsync(browser);

        // Assert
        page.Should().Contain("<title>Portfolios \u00B7 StockMarket</title>");
        page.Should().Contain("Only you can see your portfolios.");
        page.Should().Contain(EmptyState);
        PortfolioRows(page).Should().BeEmpty();
    }

    [Fact]
    public async Task Index_ShowsACreateFormThatPostsToPortfolios()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var page = await ReadPortfoliosPageAsync(browser);

        // Assert
        var form = Regex.Match(page, "<form([^>]*action=\"/portfolios\"[^>]*)>(.*?)</form>", RegexOptions.Singleline);
        form.Success.Should().BeTrue("the page has a form that posts to /portfolios");
        form.Groups[1].Value.Should().Contain("method=\"post\"");
        form.Groups[2].Value.Should().Contain(">New portfolio</label>");
        NameInput(page).Should().Contain("placeholder=\"e.g. Retirement\"");
        var button = Regex.Match(form.Groups[2].Value, "<button[^>]*>(.*?)</button>", RegexOptions.Singleline);
        TextOf(button.Groups[1].Value).Should().Be("Create");
    }

    [Fact]
    public async Task Index_OnAVisit_DoesNotFocusTheNameField()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var page = await ReadPortfoliosPageAsync(browser);

        // Assert: focusing it on every visit would open the keyboard on phones
        NameInput(page).Should().NotContain("autofocus");
    }

    [Fact]
    public async Task Index_NameField_StopsAtTheMaximumLength()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var page = await ReadPortfoliosPageAsync(browser);

        // Assert: the input tag helper writes maxlength from the input's [StringLength]
        NameInput(page).Should().Contain("maxlength=\"100\"");
    }

    [Fact]
    public async Task Index_ListsPortfoliosAToZIgnoringCase()
    {
        // Arrange: in ordinal order these would come out Banana, Cherry, apple
        var browser = await _factory.SignedInBrowserAsync();
        foreach (var name in new[] { "Banana", "apple", "Cherry" })
        {
            await CreatePortfolioAndExpectRedirectAsync(browser, name);
        }

        // Act
        var page = await ReadPortfoliosPageAsync(browser);

        // Assert
        ListedNames(page).Should().Equal("apple", "Banana", "Cherry");
    }

    [Fact]
    public async Task Index_ShowsOnlyTheSignedInUsersPortfolios()
    {
        // Arrange
        var alice = await _factory.SignedInBrowserAsync();
        var bob = await _factory.SignedInBrowserAsync();
        var alicesName = $"Alice's portfolio {Guid.NewGuid():N}";
        await CreatePortfolioAndExpectRedirectAsync(alice, alicesName);

        // Act
        var bobsPage = await ReadPortfoliosPageAsync(bob);

        // Assert
        bobsPage.Should().NotContain(alicesName);
        PortfolioRows(bobsPage).Should().BeEmpty();
    }

    [Fact]
    public async Task Index_ShowsTheNewYorkDateEachPortfolioWasCreated()
    {
        // Arrange: the app reads the real clock, so note the time on both sides of the request
        var browser = await _factory.SignedInBrowserAsync();
        var before = DateTimeOffset.UtcNow;
        await CreatePortfolioAndExpectRedirectAsync(browser, "Retirement");
        var after = DateTimeOffset.UtcNow;

        // Act
        var row = PortfolioRows(await ReadPortfoliosPageAsync(browser)).Single();

        // Assert: the two dates only differ when the request straddles midnight in New York
        row.CreatedOn.Should().BeOneOf(MarketFormat.EasternDate(before), MarketFormat.EasternDate(after));
    }

    [Fact]
    public async Task Index_MarksPortfoliosAsTheCurrentPageInTheNavbar()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var page = await ReadPortfoliosPageAsync(browser);

        // Assert: the navbar matches each link to the current controller's name
        Regex.Match(page, "<a[^>]*href=\"/portfolios\"[^>]*>").Value.Should().Contain("aria-current=\"page\"");
    }

    #endregion

    #region Create

    [Fact]
    public async Task Create_WithValidName_RedirectsToTheNewPortfolioWithAnAlert()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var response = await CreatePortfolioAsync(browser, "Retirement");

        // Assert: straight to the new portfolio, where the first deposit can be recorded
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var page = await ReadOkPageAsync(browser, response.Headers.Location!.OriginalString);
        page.Should().Contain("Portfolio “Retirement” created.");
        HeadingText(page).Should().Be("Retirement");
        ListedNames(await ReadPortfoliosPageAsync(browser)).Should().Equal("Retirement");
    }

    [Fact]
    public async Task Create_WithSurroundingSpaces_StoresTheTrimmedName()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var id = await CreatePortfolioAndGetIdAsync(browser, "   Retirement   ");

        // Assert: the alert and the heading both show the name without the spaces
        var page = await ReadOkPageAsync(browser, PortfolioUrl(id));
        page.Should().Contain("Portfolio “Retirement” created.");
        page.Should().Contain(">Retirement</h1>");
    }

    [Theory]
    [InlineData("Retirement")]
    [InlineData("RETIREMENT")]
    [InlineData("  Retirement  ")]
    public async Task Create_WithANameAlreadyInUse_ShowsFieldErrorAndKeepsOneRow(string secondName)
    {
        // Arrange: another letter case matches through SQL Server's case-insensitive collation, which the unique
        // index uses too
        var browser = await _factory.SignedInBrowserAsync();
        await CreatePortfolioAndExpectRedirectAsync(browser, "Retirement");

        // Act
        var response = await CreatePortfolioAsync(browser, secondName);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.ReadPageAsync();
        HtmlForms.FieldError(page, "Name").Should().Be(NameTaken);
        ListedNames(page).Should().Equal("Retirement");
    }

    [Fact]
    public async Task Create_WithANameAnotherAccountUses_Succeeds()
    {
        // Arrange: names are unique per account, not across accounts
        var alice = await _factory.SignedInBrowserAsync();
        var bob = await _factory.SignedInBrowserAsync();
        await CreatePortfolioAndExpectRedirectAsync(alice, "Retirement");

        // Act
        var response = await CreatePortfolioAsync(bob, "Retirement");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        ListedNames(await ReadPortfoliosPageAsync(bob)).Should().Equal("Retirement");
    }

    [Fact]
    public async Task Create_WithBlankName_ShowsRequiredMessageAndFocusesTheField()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var response = await CreatePortfolioAsync(browser, "   ");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.ReadPageAsync();
        HtmlForms.FieldError(page, "Name").Should().Be(NameRequired);
        NameInput(page).Should().Contain("autofocus").And.Contain("aria-invalid=\"true\"");
        PortfolioRows(page).Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WithNameAtMaximumLength_Succeeds()
    {
        // Arrange: 100 characters must fit the nvarchar(100) column
        var browser = await _factory.SignedInBrowserAsync();
        var name = new string('a', 100);

        // Act
        var response = await CreatePortfolioAsync(browser, name);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        ListedNames(await ReadPortfoliosPageAsync(browser)).Should().Equal(name);
    }

    [Fact]
    public async Task Create_WithNameOverMaximumLength_ShowsLengthMessage()
    {
        // Arrange: posted directly, as a client that ignores maxlength would
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var response = await CreatePortfolioAsync(browser, new string('a', 101));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        HtmlForms.FieldError(await response.ReadPageAsync(), "Name").Should().Be(NameTooLong);
    }

    [Fact]
    public async Task Create_WithoutAntiforgeryToken_Returns400AndCreatesNothing()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act: as a form on another site would post, with the visitor's cookie but no token
        var response = await browser.PostWithoutTokenAsync(PortfoliosUrl, PortfolioFields("Retirement"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        PortfolioRows(await ReadPortfoliosPageAsync(browser)).Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WithHtmlInTheName_ShowsItAsText()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        await CreatePortfolioAndExpectRedirectAsync(browser, "<b>Bold</b> picks");

        // Assert: read raw, before decoding, so the encoding itself is what's checked (in the row and the alert)
        var raw = await (await browser.GetAsync(PortfoliosUrl)).Content.ReadAsStringAsync();
        raw.Should().Contain("&lt;b&gt;Bold&lt;/b&gt; picks");
        raw.Should().NotContain("<b>Bold</b>");
    }

    [Fact]
    public async Task Portfolios_AfterLoggingOutAndBackIn_AreStillThere()
    {
        // Arrange
        var browser = _factory.CreateBrowser();
        var email = AccountSession.NewEmail();
        (await browser.RegisterAsync(email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        await CreatePortfolioAndExpectRedirectAsync(browser, "Retirement");
        (await browser.LogOutAsync()).StatusCode.Should().Be(HttpStatusCode.Redirect);

        // Act
        (await browser.LogInAsync(email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var page = await ReadPortfoliosPageAsync(browser);

        // Assert
        ListedNames(page).Should().Equal("Retirement");
    }

    #endregion

    #region Portfolio page

    [Fact]
    public async Task Index_LinksEachRowToItsPortfolio()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();
        await CreatePortfolioAndExpectRedirectAsync(browser, "Retirement");

        // Act
        var row = PortfolioRows(await ReadPortfoliosPageAsync(browser)).Single();
        var response = await browser.GetAsync(row.Href);

        // Assert
        row.Href.Should().MatchRegex("^/portfolios/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        HeadingText(await response.ReadPageAsync()).Should().Be("Retirement");
    }

    [Fact]
    public async Task Details_ShowsTheNameAsTitleAndHeading()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();
        var id = await CreatePortfolioAndGetIdAsync(browser, "Retirement");

        // Act
        var page = await ReadOkPageAsync(browser, PortfolioUrl(id));

        // Assert
        page.Should().Contain("<title>Retirement \u00B7 StockMarket</title>");
        HeadingText(page).Should().Be("Retirement");
    }

    [Fact]
    public async Task Details_ShowsTheNewYorkDateItWasCreatedAndItsCurrency()
    {
        // Arrange: the app reads the real clock, so note the time on both sides of the request
        var browser = await _factory.SignedInBrowserAsync();
        var before = DateTimeOffset.UtcNow;
        var id = await CreatePortfolioAndGetIdAsync(browser, "Retirement");
        var after = DateTimeOffset.UtcNow;

        // Act
        var page = await ReadOkPageAsync(browser, PortfolioUrl(id));

        // Assert: the two dates only differ when the request straddles midnight in New York
        LineUnderHeading(page).Should().BeOneOf(
            $"Created {MarketFormat.EasternDate(before)} \u00B7 USD",
            $"Created {MarketFormat.EasternDate(after)} \u00B7 USD");
    }

    [Fact]
    public async Task Details_ForANewPortfolio_ShowsTheEmptyState()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        var page = await ReadOkPageAsync(browser, PortfolioUrl(id));

        // Assert: the sentence alone, not a heading over an empty table
        page.Should().Contain(NoTransactions);
        page.Should().NotContain("<table").And.NotContain(">Transactions</h2>");
    }

    [Fact]
    public async Task Details_WithDeposits_ListsThemNewestFirst()
    {
        // Arrange: recorded in this order, two on the same day and then a backdated one
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();
        await RecordDepositAsync(browser, id, "1500", "2026-12-15");
        await RecordDepositAsync(browser, id, "12.50", "2026-12-15");
        await RecordDepositAsync(browser, id, "10000", "2026-12-01");

        // Act
        var page = await ReadOkPageAsync(browser, PortfolioUrl(id));

        // Assert: of the two on Dec 15, the one recorded last comes first
        TransactionRows(page).Should().Equal(
            new TransactionRow("Dec 15, 2026", "Deposit", "$12.50"),
            new TransactionRow("Dec 15, 2026", "Deposit", "$1,500.00"),
            new TransactionRow("Dec 1, 2026", "Deposit", "$10,000.00"));
        page.Should().NotContain(NoTransactions);
    }

    [Fact]
    public async Task Details_WithDeposits_NamesTheTableAndItsColumns()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();
        await RecordDepositAsync(browser, id, "1500", "2026-12-01");

        // Act
        var page = await ReadOkPageAsync(browser, PortfolioUrl(id));

        // Assert: the heading is the table's name for screen readers too, through aria-labelledby
        Regex.Match(page, "<h2[^>]*id=\"transactions-heading\"[^>]*>(.*?)</h2>").Groups[1].Value
            .Should().Be("Transactions");
        TransactionColumns(page).Should().Equal("Date", "Type", "Amount");
    }

    [Fact]
    public async Task Details_ShowsOnlyThatPortfoliosTransactions()
    {
        // Arrange: two portfolios of the same account
        var (browser, retirementId) = await _factory.SignedInWithPortfolioAsync("Retirement");
        var brokerageId = await CreatePortfolioAndGetIdAsync(browser, "Brokerage");
        await RecordDepositAsync(browser, retirementId, "100", "2026-12-01");
        await RecordDepositAsync(browser, brokerageId, "200", "2026-12-01");

        // Act
        var page = await ReadOkPageAsync(browser, PortfolioUrl(retirementId));

        // Assert
        TransactionRows(page).Select(row => row.Amount).Should().Equal("$100.00");
    }

    [Fact]
    public async Task Details_LinksToItsDepositForm()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();
        var id = await CreatePortfolioAndGetIdAsync(browser, "Retirement");

        // Act
        var page = await ReadOkPageAsync(browser, PortfolioUrl(id));

        // Assert
        LinksNamed(page, "Record a deposit").Should().Equal(DepositUrl(id));
    }

    [Fact]
    public async Task Details_LinksBackToPortfolios()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();
        var id = await CreatePortfolioAndGetIdAsync(browser, "Retirement");

        // Act
        var page = await ReadOkPageAsync(browser, PortfolioUrl(id));

        // Assert: the link above the heading; the navbar's Portfolios link is a nav-link, not an icon-link
        var backLink = Regex.Match(page, "<a class=\"icon-link[^\"]*\"[^>]*>(.*?)</a>", RegexOptions.Singleline);
        AttributeOf(backLink.Value, "href").Should().Be(PortfoliosUrl);
        TextOf(backLink.Groups[1].Value).Should().Be("Portfolios");
    }

    [Fact]
    public async Task Details_MarksPortfoliosAsTheCurrentPageInTheNavbar()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();
        var id = await CreatePortfolioAndGetIdAsync(browser, "Retirement");

        // Act
        var page = await ReadOkPageAsync(browser, PortfolioUrl(id));

        // Assert: the navbar compares controller names, so a portfolio's own page counts as Portfolios too
        Regex.Match(page, "<a class=\"nav-link[^\"]*\"[^>]*href=\"/portfolios\"[^>]*>").Value
            .Should().Contain("aria-current=\"page\"");
    }

    [Fact]
    public async Task Details_OfAnotherAccountsPortfolio_Returns404WithoutItsName()
    {
        // Arrange
        var alice = await _factory.SignedInBrowserAsync();
        var bob = await _factory.SignedInBrowserAsync();
        var alicesName = $"Alice's portfolio {Guid.NewGuid():N}";
        var id = await CreatePortfolioAndGetIdAsync(alice, alicesName);

        // Act
        var response = await bob.GetAsync(PortfolioUrl(id));

        // Assert: the same answer as an id that doesn't exist, so guessing ids reveals nothing
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.ReadPageAsync()).Should().NotContain(alicesName);
    }

    [Theory]
    [InlineData("0193a8c4-5f1e-7b2a-9c3d-4e5f6a7b8c9d")] // well formed, but no portfolio has it
    [InlineData("00000000-0000-0000-0000-000000000000")] // no guard for it: it finds nothing, like any unknown id
    [InlineData("not-a-guid")] // never reaches the action: the route's guid constraint
    public async Task Details_WithAnIdThatMatchesNothing_Returns404(string id)
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var response = await browser.GetAsync($"{PortfoliosUrl}/{id}");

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
        var id = await CreatePortfolioAndGetIdAsync(owner, "Retirement");
        var visitor = _factory.CreateBrowser();

        // Act
        var redirect = await visitor.GetAsync(PortfolioUrl(id));
        var login = await visitor.LogInAsync(email, returnUrl: PortfolioUrl(id));

        // Assert
        PathAndQuery(redirect).Should().Be($"/account/login?ReturnUrl=%2Fportfolios%2F{id}");
        login.Headers.Location!.OriginalString.Should().Be(PortfolioUrl(id));
        (await visitor.GetAsync(PortfolioUrl(id))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    #endregion

    #region Helpers

    /// <summary>The name field's input tag.</summary>
    private static string NameInput(string page) => Regex.Match(page, "<input[^>]*id=\"Name\"[^>]*>").Value;

    /// <summary>The names in the list, in page order.</summary>
    private static List<string> ListedNames(string page) => PortfolioRows(page).Select(row => row.Name).ToList();

    #endregion
}
