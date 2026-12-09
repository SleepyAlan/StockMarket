using FluentAssertions;
using StockMarket.Application.Common.Exceptions;
using StockMarket.IntegrationTests.Fixtures;
using StockMarket.IntegrationTests.Helpers;
using System.Net;
using System.Text.RegularExpressions;
using static StockMarket.IntegrationTests.Helpers.WatchlistPages;

namespace StockMarket.IntegrationTests.Web;

/// <summary>
/// Adding a stock to a watchlist through the whole pipeline: registering a listing the first time anyone adds it, with
/// or without a company profile, the redirect back to the stock's page with its alert, a stock that's already there,
/// market data that's down, stocks that can't be found or can't be parsed, another account's watchlist, the
/// antiforgery token and the sign-in redirect.
/// </summary>
/// <remarks>
/// These tests post the fields the stock page's Add menu sends, with a token from the watchlists page: that page reads
/// only the database, so a test can take market data down before posting. Posting the menu's own form from the stock
/// page is in <see cref="StockDetailsWatchlistMenuTests"/>.
/// </remarks>
[Collection(DatabaseWebCollection.Name)]
public sealed class WatchlistAddStockTests
{
    private const string NotAdded =
        "wasn't added because stock data isn't available right now. Try again in a minute.";

    private readonly DatabaseWebFactory _factory;

    public WatchlistAddStockTests(DatabaseWebFactory factory)
    {
        _factory = factory;
        _factory.ResetFakes();
    }

    #region Adding

    [Fact]
    public async Task AddStock_NewStock_RedirectsToItsPageWithAnAlert()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Alpha Industries Inc");

        // Act
        var response = await SubmitAddAsync(browser, id, symbol, "XNAS", "Tech");

        // Assert: U+201C and U+201D around the name, as in the create alert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(stockUrl);
        (await ReadOkPageAsync(browser, stockUrl)).Should().Contain($"{symbol} added to “Tech”.");
    }

    [Fact]
    public async Task AddStock_NewStock_RegistersItWithItsProfilesNameAndListsItInTheWatchlist()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        _factory.ListInCatalogue(symbol, "XNAS", "Alpha Industries Inc");

        // Act
        await SubmitAddAsync(browser, id, symbol, "XNAS", "Tech");

        // Assert: the row's company name is the one registration took from the profile
        (await _factory.IsRegisteredAsync(symbol, "XNAS")).Should().BeTrue();
        var row = StockRows(await ReadOkPageAsync(browser, DetailsUrl(id))).Should().ContainSingle().Which;
        row.Href.Should().Be($"/stocks/XNAS/{symbol}");
        row.Text.Should().StartWith($"{symbol} Alpha Industries Inc Added ");
    }

    [Fact]
    public async Task AddStock_StoredStock_IsAddedWhileMarketDataIsDown()
    {
        // Arrange: another of the user's watchlists already holds the stock, so its listing is stored
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var otherId = await CreateWatchlistAndGetIdAsync(browser, "Older list");
        var symbol = NewSymbol();
        await _factory.AddStocksAsync(otherId, (symbol, "XNAS", "Beta Holdings"));
        _factory.FailAllMarketData();

        // Act
        var response = await SubmitAddAsync(browser, id, symbol, "XNAS", "Tech");

        // Assert: a stored listing needs no provider, so the user's own data stays usable during an outage
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        StockRows(await ReadOkPageAsync(browser, DetailsUrl(id))).Should().ContainSingle()
            .Which.Href.Should().Be($"/stocks/XNAS/{symbol}");
    }

    [Fact]
    public async Task AddStock_AlreadyInTheWatchlist_RedirectsWithTheSameAlertAndKeepsOneRow()
    {
        // Arrange: added once, and that alert already shown, as when a second tab still has the old page
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Gamma Corp");
        await SubmitAddAsync(browser, id, symbol, "XNAS", "Tech");
        await ReadOkPageAsync(browser, stockUrl);

        // Act
        var response = await SubmitAddAsync(browser, id, symbol, "XNAS", "Tech");

        // Assert: not an error page; the same alert as the first time, shown once, and still one row
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(stockUrl);
        var page = await ReadOkPageAsync(browser, stockUrl);
        Regex.Matches(page, Regex.Escape($"{symbol} added to “Tech”.")).Count.Should().Be(1);
        StockRows(await ReadOkPageAsync(browser, DetailsUrl(id))).Should().ContainSingle();
    }

    [Fact]
    public async Task AddStock_WithoutAWatchlistName_UsesTheGenericAlert()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Kappa Inc");

        // Act
        await SubmitAddAsync(browser, id, symbol, "XNAS", watchlistName: null);

        // Assert
        (await ReadOkPageAsync(browser, stockUrl)).Should().Contain($"{symbol} added to your watchlist.");
    }

    [Fact]
    public async Task AddStock_WithMarkupInTheWatchlistNameField_ShowsItAsText()
    {
        // Arrange: the name field is display text sent by the client, so it's encoded like any other text
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Iota Labs");

        // Act
        await SubmitAddAsync(browser, id, symbol, "XNAS", "<b>Tech</b>");

        // Assert: read raw, before decoding, so the encoding itself is what's checked
        var raw = await (await browser.GetAsync(stockUrl)).Content.ReadAsStringAsync();
        raw.Should().Contain("&lt;b&gt;Tech&lt;/b&gt;");
        raw.Should().NotContain("<b>Tech</b>");
    }

    #endregion

    #region Without a company profile

    [Fact]
    public async Task AddStock_NewStockWithoutAProfile_RedirectsToItsPageShowingItAdded()
    {
        // Arrange: listed in the catalogue with no company profile, as SPY and most ETFs are
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Funds");
        var symbol = NewSymbol();
        var stockUrl = _factory.ListInCatalogueWithoutProfile(symbol, "ARCX", "OMEGA S&P 500 ETF TRUST");

        // Act
        var response = await SubmitAddAsync(browser, id, symbol, "ARCX", "Funds");

        // Assert: the success alert rather than an error page, and the menu button now counts the watchlist
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(stockUrl);
        var page = await ReadOkPageAsync(browser, stockUrl);
        page.Should().Contain($"{symbol} added to “Funds”.");
        WatchlistMenuButton(page).Should().Be("In 1 watchlist");
    }

    [Fact]
    public async Task AddStock_NewStockWithoutAProfile_RegistersItUnderTheCataloguesName()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Funds");
        var symbol = NewSymbol();
        _factory.ListInCatalogueWithoutProfile(symbol, "ARCX", "OMEGA S&P 500 ETF TRUST");

        // Act
        await SubmitAddAsync(browser, id, symbol, "ARCX", "Funds");

        // Assert: the row shows the name exactly as the catalogue gives it, uppercase included
        (await _factory.IsRegisteredAsync(symbol, "ARCX")).Should().BeTrue();
        var row = StockRows(await ReadOkPageAsync(browser, DetailsUrl(id))).Should().ContainSingle().Which;
        row.Href.Should().Be($"/stocks/ARCX/{symbol}");
        row.Text.Should().StartWith($"{symbol} OMEGA S&P 500 ETF TRUST Added ");
    }

    #endregion

    #region Market data down

    [Fact]
    public async Task AddStock_NewStockWhileMarketDataIsDown_RedirectsWithAWarningAndAddsNothing()
    {
        // Arrange: listed, but nobody has added it, so adding it needs the catalogue, which is down
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Delta Inc");
        _factory.FailAllMarketData();

        // Act
        var response = await SubmitAddAsync(browser, id, symbol, "XNAS", "Tech");

        // Assert: the stock page can't check the listing either, so it answers 503, with the warning above it
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(stockUrl);
        var stockPage = await browser.GetAsync(stockUrl);
        stockPage.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await stockPage.ReadPageAsync()).Should().Contain($"{symbol} {NotAdded}");
        StockRows(await ReadOkPageAsync(browser, DetailsUrl(id))).Should().BeEmpty();
        (await _factory.IsRegisteredAsync(symbol, "XNAS")).Should().BeFalse();
    }

    [Fact]
    public async Task AddStock_NewStockWhileOnlyProfilesAreDown_ShowsTheWarningOnTheStockPage()
    {
        // Arrange: the catalogue answers, so the stock page renders; registering also needs the profile
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Epsilon Ltd");
        _factory.Profiles.Failure = new MarketDataUnavailableException(
            "Fake", MarketDataFailureReason.RateLimited, "Provider returned 429.");

        // Act
        await SubmitAddAsync(browser, id, symbol, "XNAS", "Tech");

        // Assert
        (await ReadOkPageAsync(browser, stockUrl)).Should().Contain($"{symbol} {NotAdded}");
        StockRows(await ReadOkPageAsync(browser, DetailsUrl(id))).Should().BeEmpty();
    }

    #endregion

    #region Refused

    [Fact]
    public async Task AddStock_UnlistedStock_Returns404AndRegistersNothing()
    {
        // Arrange: the fake catalogue doesn't list this symbol
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();

        // Act
        var response = await SubmitAddAsync(browser, id, symbol, "XNAS", "Tech");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _factory.IsRegisteredAsync(symbol, "XNAS")).Should().BeFalse();
        StockRows(await ReadOkPageAsync(browser, DetailsUrl(id))).Should().BeEmpty();
    }

    [Fact]
    public async Task AddStock_OnAnUnsupportedExchange_Returns404()
    {
        // Arrange: like Finnhub's provider, the fake throws NotSupportedException for XLON, so this is a 500 unless
        // registration checks the exchange before asking it
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");

        // Act
        var response = await SubmitAddAsync(browser, id, "VOD", "XLON", "Tech");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(null, "MSFT")]
    [InlineData("XN", "MSFT")] // a MIC has four characters
    [InlineData("XNAS", "M!SFT")] // '!' can't appear in a ticker
    public async Task AddStock_WithAMalformedMicOrSymbol_Returns400(string? mic, string? symbol)
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");

        // Act: with a valid token, so the 400 is the action's answer, not antiforgery's
        var response = await SubmitAddAsync(browser, id, symbol, mic, "Tech");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AddStock_ToAnotherAccountsWatchlist_Returns404AndRegistersNothing()
    {
        // Arrange: Bob posts to Alice's watchlist with his own valid token, for a stock nobody has added
        var (alice, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var bob = await _factory.SignedInBrowserAsync();
        var symbol = NewSymbol();
        _factory.ListInCatalogue(symbol, "XNAS", "Zeta Group");

        // Act
        var response = await SubmitAddAsync(bob, id, symbol, "XNAS", "Tech");

        // Assert: the same answer as an id that doesn't exist, given before the stock was looked up
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _factory.IsRegisteredAsync(symbol, "XNAS")).Should().BeFalse();
        StockRows(await ReadOkPageAsync(alice, DetailsUrl(id))).Should().BeEmpty();
    }

    [Theory]
    [InlineData("0193a8c4-5f1e-7b2a-9c3d-4e5f6a7b8c9d")] // well formed, but no watchlist has it
    [InlineData("00000000-0000-0000-0000-000000000000")] // no shortcut: it reaches the database and matches nothing
    [InlineData("not-a-guid")] // never reaches the action: the route's guid constraint
    public async Task AddStock_WithAWatchlistIdThatMatchesNothing_Returns404(string watchlistId)
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();
        var symbol = NewSymbol();
        _factory.ListInCatalogue(symbol, "XNAS", "Lambda Corp");

        // Act
        var response = await browser.SubmitAsync(
            WatchlistsUrl, $"/watchlists/{watchlistId}/stocks", AddFields(symbol, "XNAS", "Tech"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AddStock_WithoutAntiforgeryToken_Returns400AndAddsNothing()
    {
        // Arrange
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        _factory.ListInCatalogue(symbol, "XNAS", "Mu Holdings");

        // Act: as a form on another site would post, with the visitor's cookie but no token
        var response = await browser.PostWithoutTokenAsync(AddUrl(id), AddFields(symbol, "XNAS", "Tech"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _factory.IsRegisteredAsync(symbol, "XNAS")).Should().BeFalse();
        StockRows(await ReadOkPageAsync(browser, DetailsUrl(id))).Should().BeEmpty();
    }

    [Fact]
    public async Task AddStock_WhenSignedOut_RedirectsToLoginAndAddsNothing()
    {
        // Arrange
        var (owner, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        _factory.ListInCatalogue(symbol, "XNAS", "Nu Partners");
        var visitor = _factory.CreateBrowser();

        // Act: no token either; authorization runs before MVC's antiforgery filter, so this is a redirect, not a 400
        var response = await visitor.PostWithoutTokenAsync(AddUrl(id), AddFields(symbol, "XNAS", "Tech"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        PathAndQuery(response).Should().StartWith("/account/login?ReturnUrl=");
        (await _factory.IsRegisteredAsync(symbol, "XNAS")).Should().BeFalse();
        StockRows(await ReadOkPageAsync(owner, DetailsUrl(id))).Should().BeEmpty();
    }

    #endregion

    #region Helpers

    /// <summary>
    /// The fields the stock page's Add menu posts: the stock, and the watchlist's name for the alert. A null value
    /// isn't sent at all.
    /// </summary>
    private static Dictionary<string, string?> AddFields(string? symbol, string? mic, string? watchlistName) => new()
    {
        ["mic"] = mic,
        ["symbol"] = symbol,
        ["watchlistName"] = watchlistName
    };

    /// <summary>Posts the add fields with a token from the watchlists page, which reads only the database.</summary>
    private static Task<HttpResponseMessage> SubmitAddAsync(
        HttpClient browser, Guid id, string? symbol, string? mic, string? watchlistName) =>
        browser.SubmitAsync(WatchlistsUrl, AddUrl(id), AddFields(symbol, mic, watchlistName));

    #endregion
}
