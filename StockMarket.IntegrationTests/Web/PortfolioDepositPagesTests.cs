using FluentAssertions;
using StockMarket.Domain.Entities;
using StockMarket.Domain.Services;
using StockMarket.IntegrationTests.Fixtures;
using StockMarket.IntegrationTests.Helpers;
using StockMarket.Web.Presentation;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using static StockMarket.IntegrationTests.Helpers.PortfolioPages;
using static StockMarket.IntegrationTests.Helpers.WatchlistPages;

namespace StockMarket.IntegrationTests.Web;

/// <summary>
/// The deposit form through the whole pipeline: who can open it and post to it, what it shows on arrival and after an
/// error, how typed amounts are read, and what ends up in SQL Server. Every test registers its own accounts, so no
/// test depends on another.
/// </summary>
/// <remarks>
/// The app reads the real clock, so a test that needs "today" notes New York's date on both sides of its request. The
/// two only differ when the request straddles midnight there.
/// </remarks>
[Collection(DatabaseWebCollection.Name)]
public sealed class PortfolioDepositPagesTests
{
    private const string AmountField = "Deposit.Amount";
    private const string DateField = "Deposit.Date";
    private const string AmountBoxId = "Deposit_Amount";
    private const string DateBoxId = "Deposit_Date";

    /// <summary>A date that's in the past whenever the tests run.</summary>
    private const string PastDate = "2026-12-01";

    private readonly DatabaseWebFactory _factory;

    public PortfolioDepositPagesTests(DatabaseWebFactory factory)
    {
        _factory = factory;
        _factory.ResetFakes();
    }

    #region Signed out

    [Fact]
    public async Task DepositForm_WhenSignedOut_RedirectsToLoginAndComesBack()
    {
        // Arrange
        var email = await _factory.CreateUserAsync();
        var owner = _factory.CreateBrowser();
        (await owner.LogInAsync(email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var id = await CreatePortfolioAndGetIdAsync(owner, "Retirement");
        var visitor = _factory.CreateBrowser();

        // Act
        var redirect = await visitor.GetAsync(DepositUrl(id));
        var login = await visitor.LogInAsync(email, returnUrl: DepositUrl(id));

        // Assert
        PathAndQuery(redirect).Should().Be($"/account/login?ReturnUrl=%2Fportfolios%2F{id}%2Fdeposit");
        login.Headers.Location!.OriginalString.Should().Be(DepositUrl(id));
        (await visitor.GetAsync(DepositUrl(id))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deposit_WhenSignedOut_RedirectsToLoginWithTheFormAsReturnUrl()
    {
        // Arrange: as when a session expires while the form is open
        var (_, id) = await _factory.SignedInWithPortfolioAsync();
        var visitor = _factory.CreateBrowser();

        // Act: no token either; authorization runs before MVC's antiforgery filter, so this is a redirect, not a 400
        var response = await visitor.PostWithoutTokenAsync(DepositUrl(id), DepositFields("1500", PastDate));

        // Assert: the return URL also answers a GET, so logging in shows the form instead of a 405
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        PathAndQuery(response).Should().Be($"/account/login?ReturnUrl=%2Fportfolios%2F{id}%2Fdeposit");
        (await _factory.StoredTransactionsAsync(id)).Should().BeEmpty();
    }

    #endregion

    #region Someone else's portfolio, or none

    [Fact]
    public async Task DepositForm_ForAnotherAccountsPortfolio_Returns404WithoutItsName()
    {
        // Arrange
        var alicesName = $"Alice's portfolio {Guid.NewGuid():N}";
        var (_, alicesId) = await _factory.SignedInWithPortfolioAsync(alicesName);
        var bob = await _factory.SignedInBrowserAsync();

        // Act
        var response = await bob.GetAsync(DepositUrl(alicesId));

        // Assert: the same answer as an id that doesn't exist, so guessing ids reveals nothing
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.ReadPageAsync()).Should().NotContain(alicesName);
    }

    [Fact]
    public async Task Deposit_ToAnotherAccountsPortfolio_Returns404AndRecordsNothing()
    {
        // Arrange
        var (_, alicesId) = await _factory.SignedInWithPortfolioAsync();
        var bob = await _factory.SignedInBrowserAsync();

        // Act: with a valid token from one of Bob's own pages, so only the owner check is in the way
        var response = await bob.SubmitAsync(PortfoliosUrl, DepositUrl(alicesId), DepositFields("1500", PastDate));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _factory.StoredTransactionsAsync(alicesId)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("0193a8c4-5f1e-7b2a-9c3d-4e5f6a7b8c9d")] // well formed, but no portfolio has it
    [InlineData("not-a-guid")] // never reaches the action: the route's guid constraint
    public async Task DepositForm_WithAnIdThatMatchesNothing_Returns404(string id)
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var response = await browser.GetAsync($"{PortfoliosUrl}/{id}/deposit");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    #endregion

    #region Deposit form

    [Fact]
    public async Task DepositForm_ShowsItsTitleAndWhichPortfolioItsFor()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync("Retirement");

        // Act
        var page = await ReadOkPageAsync(browser, DepositUrl(id));

        // Assert
        page.Should().Contain("<title>Record a deposit \u00B7 StockMarket</title>");
        HeadingText(page).Should().Be("Record a deposit");
        LineUnderHeading(page).Should().Be("To Retirement");
    }

    [Fact]
    public async Task DepositForm_LinksBackToThePortfolio()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync("Retirement");

        // Act
        var page = await ReadOkPageAsync(browser, DepositUrl(id));

        // Assert
        LinksNamed(page, "Retirement").Should().Equal(PortfolioUrl(id));
    }

    [Fact]
    public async Task DepositForm_PostsToItsOwnUrlAndIsMarkedSubmitOnce()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        var page = await ReadOkPageAsync(browser, DepositUrl(id));

        // Assert: site.js looks for the marker and disables the button, so a double-click records one deposit
        var form = Regex.Match(
            page, $"<form([^>]*action=\"{DepositUrl(id)}\"[^>]*)>(.*?)</form>", RegexOptions.Singleline);
        form.Success.Should().BeTrue("the page has a form that posts to its own URL");
        form.Groups[1].Value.Should().Contain("method=\"post\"").And.Contain("data-submit-once");
        TextOf(Regex.Match(form.Groups[2].Value, "<button type=\"submit\".*?</button>", RegexOptions.Singleline).Value)
            .Should().Be("Record deposit");
    }

    [Fact]
    public async Task DepositForm_AmountBox_IsABlankTextBoxWithTheNumericKeypad()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        var page = await ReadOkPageAsync(browser, DepositUrl(id));

        // Assert: in a focused type="number" box the mouse wheel changes the amount
        var amountBox = InputTag(page, AmountBoxId);
        AttributeOf(amountBox, "type").Should().Be("text");
        AttributeOf(amountBox, "inputmode").Should().Be("decimal");
        AttributeOf(amountBox, "value").Should().BeEmpty();
    }

    [Fact]
    public async Task DepositForm_ShowsThePortfoliosCurrencyBesideTheAmount()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        var page = await ReadOkPageAsync(browser, DepositUrl(id));

        // Assert
        Regex.Match(page, "<span[^>]*id=\"deposit-currency\"[^>]*>(.*?)</span>").Groups[1].Value.Should().Be("USD");
    }

    [Fact]
    public async Task DepositForm_DateBox_StartsAtTodayInNewYorkAndEndsThere()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();
        var before = TodayInNewYork();

        // Act
        var page = await ReadOkPageAsync(browser, DepositUrl(id));
        var after = TodayInNewYork();

        // Assert: a date box reads and writes yyyy-MM-dd, whatever format it shows
        var dateBox = InputTag(page, DateBoxId);
        AttributeOf(dateBox, "type").Should().Be("date");
        AttributeOf(dateBox, "value").Should().BeOneOf(before.ToString("O"), after.ToString("O"));
        AttributeOf(dateBox, "min").Should().Be("1900-01-01");
        AttributeOf(dateBox, "max").Should().BeOneOf(before.ToString("O"), after.ToString("O"));
        page.Should().ContainAny(
            $"Today in New York is {MarketFormat.Date(before)}.", $"Today in New York is {MarketFormat.Date(after)}.");
    }

    [Fact]
    public async Task DepositForm_OnAVisit_FocusesTheAmount()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        var page = await ReadOkPageAsync(browser, DepositUrl(id));

        // Assert: recording a deposit is all the page is for
        FocusedInputs(page).Should().Equal(AmountBoxId);
    }

    [Fact]
    public async Task DepositForm_WithHtmlInThePortfoliosName_ShowsItAsText()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync("<b>Bold</b> picks");

        // Act: read raw, before decoding, so the encoding itself is what's checked
        var raw = await (await browser.GetAsync(DepositUrl(id))).Content.ReadAsStringAsync();

        // Assert
        raw.Should().Contain("&lt;b&gt;Bold&lt;/b&gt; picks");
        raw.Should().NotContain("<b>Bold</b>");
    }

    #endregion

    #region Recording

    [Fact]
    public async Task Deposit_WithAValidAmountAndDate_RedirectsToThePortfolioWithAnAlert()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        var response = await RecordDepositAsync(browser, id, "1500", PastDate);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(PortfolioUrl(id));
        var page = await ReadOkPageAsync(browser, PortfolioUrl(id));
        page.Should().Contain("Deposit of $1,500.00 recorded for Dec 1, 2026.");
    }

    [Fact]
    public async Task Deposit_WithAValidAmountAndDate_ListsItOnThePortfoliosPage()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        var response = await RecordDepositAsync(browser, id, "1500.50", PastDate);

        // Assert: on the page the redirect leads to
        var page = await ReadOkPageAsync(browser, response.Headers.Location!.OriginalString);
        TransactionRows(page).Should().Equal(new TransactionRow("Dec 1, 2026", "Deposit", "$1,500.50"));
    }

    [Fact]
    public async Task Deposit_WithAValidAmountAndDate_StoresIt()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        await RecordDepositAsync(browser, id, "1500.50", PastDate);

        // Assert
        var stored = (await _factory.StoredTransactionsAsync(id)).Should().ContainSingle().Subject;
        stored.Type.Should().Be(PortfolioTransactionType.Deposit);
        stored.Amount.Should().Be(1500.50m);
        stored.Date.Should().Be(new DateOnly(2026, 12, 1));
    }

    [Fact]
    public async Task Deposit_ASecondTime_StoresBothInTheOrderRecorded()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();
        await RecordDepositAsync(browser, id, "100", PastDate);

        // Act: a request of its own, so it counts on from what the first one stored
        await RecordDepositAsync(browser, id, "200", PastDate);

        // Assert
        (await _factory.StoredTransactionsAsync(id)).Select(deposit => (deposit.Sequence, deposit.Amount))
            .Should().Equal((1, 100m), (2, 200m));
    }

    [Theory]
    [InlineData("1,500.50", "1500.50")]
    [InlineData("12,50", "12.50")] // a decimal comma, as some phones' keypads type it; MVC's own binder reads 1,250
    public async Task Deposit_WithACommaInTheAmount_RecordsTheAmountMeant(string typed, string recorded)
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        await RecordDepositAsync(browser, id, typed, PastDate);

        // Assert
        (await _factory.StoredTransactionsAsync(id)).Select(deposit => deposit.Amount)
            .Should().Equal(decimal.Parse(recorded, CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Deposit_OnAServerSetToGerman_RecordsTheSameAmount()
    {
        // Arrange: in German "1500.50" is 150050, which is what MVC's own binder would record. No other test sees the
        // change: an async method's culture never reaches its caller.
        var (browser, id) = await SignedInWithTheTestsCultureAsync();
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");

        // Act
        await RecordDepositAsync(browser, id, "1500.50", PastDate);

        // Assert
        (await _factory.StoredTransactionsAsync(id)).Select(deposit => deposit.Amount).Should().Equal(1500.50m);
    }

    [Fact]
    public async Task Deposit_OnAServerSetToGerman_ShowsTheSameAlertAndRow()
    {
        // Arrange: German would write the amount 1.500,50 and shorten December to "Dez"
        var (browser, id) = await SignedInWithTheTestsCultureAsync();
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");

        // Act
        await RecordDepositAsync(browser, id, "1500.50", PastDate);
        var page = await ReadOkPageAsync(browser, PortfolioUrl(id));

        // Assert
        page.Should().Contain("Deposit of $1,500.50 recorded for Dec 1, 2026.");
        TransactionRows(page).Should().Equal(new TransactionRow("Dec 1, 2026", "Deposit", "$1,500.50"));
    }

    [Fact]
    public async Task Deposit_WithoutAntiforgeryToken_Returns400AndRecordsNothing()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act: as a form on another site would post, with the visitor's cookie but no token
        var response = await browser.PostWithoutTokenAsync(DepositUrl(id), DepositFields("1500", PastDate));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _factory.StoredTransactionsAsync(id)).Should().BeEmpty();
    }

    #endregion

    #region Rejected input

    [Fact]
    public async Task Deposit_WithBothFieldsBlank_AsksForEachAndRecordsNothing()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        var response = await RecordDepositAsync(browser, id, amount: "", date: "");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.ReadPageAsync();
        HtmlForms.FieldError(page, AmountField).Should().Be("Enter an amount.");
        HtmlForms.FieldError(page, DateField).Should().Be("Enter a date.");
        (await _factory.StoredTransactionsAsync(id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Deposit_WithAnAmountItCantRead_ShowsHowToWriteOneAndKeepsWhatWasTyped()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        var response = await RecordDepositAsync(browser, id, "$1,500", PastDate);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.ReadPageAsync();
        HtmlForms.FieldError(page, AmountField).Should().Be("Enter an amount such as 1500 or 1,500.50.");
        AttributeOf(InputTag(page, AmountBoxId), "value").Should().Be("$1,500");
        AttributeOf(InputTag(page, DateBoxId), "value").Should().Be(PastDate);
        (await _factory.StoredTransactionsAsync(id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Deposit_OfZero_ShowsTheAllowedRangeAndRecordsNothing()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        var response = await RecordDepositAsync(browser, id, "0", PastDate);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        HtmlForms.FieldError(await response.ReadPageAsync(), AmountField)
            .Should().Be("Enter an amount from 0.01 to 999,999,999.99.");
        (await _factory.StoredTransactionsAsync(id)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("9999-12-31")]
    [InlineData("0026-12-15")] // what a browser's date box posts when the year is typed as 26
    public async Task Deposit_WithADateOutsideTheLimits_ShowsTheAllowedDatesAndRecordsNothing(string date)
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();
        var before = TodayInNewYork();

        // Act
        var response = await RecordDepositAsync(browser, id, "1500", date);
        var after = TodayInNewYork();

        // Assert: the message names today in New York, so the hint that says the same gives way to it. The date box
        // still ends today: ending at the refused date, it would offer days the domain refuses again.
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.ReadPageAsync();
        HtmlForms.FieldError(page, DateField).Should().BeOneOf(AllowedDates(before), AllowedDates(after));
        page.Should().NotContain("Today in New York is");
        AttributeOf(InputTag(page, DateBoxId), "max").Should().BeOneOf(before.ToString("O"), after.ToString("O"));
        (await _factory.StoredTransactionsAsync(id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Deposit_WithARefusedDateOnAServerSetToGerman_ShowsTheSameMessage()
    {
        // Arrange: German would shorten January to "Jan." with a point
        var (browser, id) = await SignedInWithTheTestsCultureAsync();
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        var before = TodayInNewYork();

        // Act
        var response = await RecordDepositAsync(browser, id, "1500", "9999-12-31");
        var after = TodayInNewYork();

        // Assert
        HtmlForms.FieldError(await response.ReadPageAsync(), DateField)
            .Should().BeOneOf(AllowedDates(before), AllowedDates(after));
    }

    [Theory]
    [InlineData("", "", AmountBoxId)] // both wrong: the first one
    [InlineData("", PastDate, AmountBoxId)]
    [InlineData("1500", "", DateBoxId)]
    public async Task Deposit_AfterAnError_FocusesTheFirstFieldThatHasOne(string amount, string date, string focusedId)
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithPortfolioAsync();

        // Act
        var response = await RecordDepositAsync(browser, id, amount, date);

        // Assert
        var page = await response.ReadPageAsync();
        FocusedInputs(page).Should().Equal(focusedId);
        InputTag(page, focusedId).Should().Contain("aria-invalid=\"true\"");
    }

    #endregion

    #region Helpers

    /// <summary>
    /// A browser signed in as a new account, with one empty portfolio, whose requests run in the test's own culture: a
    /// client made while PreserveExecutionContext is on keeps doing that. The test sets the culture itself afterwards,
    /// because one set in here would be gone when this method returns.
    /// </summary>
    private async Task<(HttpClient Browser, Guid Id)> SignedInWithTheTestsCultureAsync()
    {
        _factory.Server.PreserveExecutionContext = true;
        var browser = _factory.CreateBrowser();
        _factory.Server.PreserveExecutionContext = false;
        (await browser.RegisterAsync(AccountSession.NewEmail())).StatusCode.Should().Be(HttpStatusCode.Redirect);
        return (browser, await CreatePortfolioAndGetIdAsync(browser, "Retirement"));
    }

    /// <summary>The input tag with this id.</summary>
    private static string InputTag(string page, string id) =>
        Regex.Match(page, $"<input[^>]*id=\"{id}\"[^>]*>").Value;

    /// <summary>The ids of the inputs that ask for the focus, in page order. More than one would be a mistake.</summary>
    private static List<string> FocusedInputs(string page) =>
        Regex.Matches(page, "<input[^>]*\\sautofocus[^>]*>")
            .Select(input => AttributeOf(input.Value, "id"))
            .ToList();

    private static DateOnly TodayInNewYork() => MarketTime.TradingDate(DateTimeOffset.UtcNow);

    private static string AllowedDates(DateOnly today) =>
        $"Enter a date from Jan 1, 1900 to {MarketFormat.Date(today)} (today in New York).";

    #endregion
}
