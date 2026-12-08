using FluentAssertions;
using StockMarket.IntegrationTests.Fixtures;
using StockMarket.IntegrationTests.Helpers;
using System.Net;
using System.Text.RegularExpressions;
using static StockMarket.IntegrationTests.Helpers.WatchlistPages;

namespace StockMarket.IntegrationTests.Web;

/// <summary>
/// Removing a stock from a watchlist's page through the whole pipeline: the form each row renders, the antiforgery
/// token, the redirect back with its alert, a stock that's already gone, another account's watchlist, ids that match
/// nothing, and the sign-in redirect. Stocks are seeded straight into the database until the stock page can add them
/// (5D.3b).
/// </summary>
[Collection(DatabaseWebCollection.Name)]
public sealed class WatchlistRemoveStockTests
{
    private readonly DatabaseWebFactory _factory;

    public WatchlistRemoveStockTests(DatabaseWebFactory factory)
    {
        _factory = factory;
        _factory.ResetFakes();
    }

    #region The form

    [Fact]
    public async Task Details_GivesEachStockARemoveFormForItsOwnListing()
    {
        // Arrange
        var (browser, id, stocks) = await WatchlistWithStocksAsync("Alpha Industries", "Beta Holdings");

        // Act
        var page = await ReadOkPageAsync(browser, DetailsUrl(id));

        // Assert: a POST with the token for each row, in the rows' order; the button's hidden text names the stock
        RemoveForms(page).Should().Equal(stocks.Select(stock => new RemoveForm(
            Action: RemoveUrl(id, stock.StockListingId),
            Method: "post",
            Symbol: stock.Symbol,
            Button: $"Remove {stock.Symbol}",
            HasToken: true)));
    }

    #endregion

    #region Removing

    [Fact]
    public async Task RemoveStock_RedirectsBackToTheWatchlistWithAnAlertAndWithoutThatRow()
    {
        // Arrange
        var (browser, id, stocks) = await WatchlistWithStocksAsync("Alpha Industries", "Beta Holdings");
        var (alpha, beta) = (stocks[0], stocks[1]);

        // Act
        var response = await SubmitRemoveAsync(browser, id, alpha);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(DetailsUrl(id));
        var page = await ReadOkPageAsync(browser, DetailsUrl(id));
        page.Should().Contain($"{alpha.Symbol} removed from this watchlist.");
        StockRows(page).Select(row => row.Href).Should().Equal($"/stocks/XNAS/{beta.Symbol}");
    }

    [Fact]
    public async Task RemoveStock_TheLastStock_LeavesTheEmptyState()
    {
        // Arrange
        var (browser, id, stocks) = await WatchlistWithStocksAsync("Alpha Industries");

        // Act
        await SubmitRemoveAsync(browser, id, stocks[0]);

        // Assert
        var page = await ReadOkPageAsync(browser, DetailsUrl(id));
        page.Should().Contain("This watchlist has no stocks yet.");
        StockRows(page).Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveStock_WhenTheStockWasAlreadyRemoved_RedirectsWithTheSameAlert()
    {
        // Arrange: removed once and that alert already shown, as when a second tab still has the old page
        var (browser, id, stocks) = await WatchlistWithStocksAsync("Alpha Industries");
        await SubmitRemoveAsync(browser, id, stocks[0]);
        await ReadOkPageAsync(browser, DetailsUrl(id));

        // Act
        var response = await SubmitRemoveAsync(browser, id, stocks[0]);

        // Assert: not an error page; the same alert as the first time, shown once
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(DetailsUrl(id));
        var page = await ReadOkPageAsync(browser, DetailsUrl(id));
        Regex.Matches(page, Regex.Escape($"{stocks[0].Symbol} removed from this watchlist.")).Count.Should().Be(1);
    }

    [Fact]
    public async Task RemoveStock_WhenMarketDataIsDown_StillWorks()
    {
        // Arrange: removing reads and writes only the database
        var (browser, id, stocks) = await WatchlistWithStocksAsync("Alpha Industries");
        _factory.FailAllMarketData();

        // Act
        var response = await SubmitRemoveAsync(browser, id, stocks[0]);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        StockRows(await ReadOkPageAsync(browser, DetailsUrl(id))).Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveStock_WithMarkupInTheSymbolField_ShowsItAsText()
    {
        // Arrange: the symbol field is display text sent by the client, so it's encoded like any other text
        var (browser, id, stocks) = await WatchlistWithStocksAsync("Alpha Industries");

        // Act
        await browser.SubmitAsync(DetailsUrl(id), RemoveUrl(id, stocks[0].StockListingId),
            new Dictionary<string, string?> { ["symbol"] = "<b>X</b>" });

        // Assert: read raw, before decoding, so the encoding itself is what's checked
        var raw = await (await browser.GetAsync(DetailsUrl(id))).Content.ReadAsStringAsync();
        raw.Should().Contain("&lt;b&gt;X&lt;/b&gt; removed from this watchlist.");
        raw.Should().NotContain("<b>X</b>");
    }

    #endregion

    #region Refused

    [Fact]
    public async Task RemoveStock_FromAnotherAccountsWatchlist_Returns404AndKeepsTheStock()
    {
        // Arrange: Bob posts Alice's form, with his own valid token
        var (alice, id, stocks) = await WatchlistWithStocksAsync("Alpha Industries");
        var bob = await _factory.SignedInBrowserAsync();

        // Act
        var response = await bob.SubmitAsync(
            WatchlistsUrl, RemoveUrl(id, stocks[0].StockListingId), SymbolField(stocks[0]));

        // Assert: the same answer as an id that doesn't exist, so guessing ids reveals nothing
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        StockRows(await ReadOkPageAsync(alice, DetailsUrl(id))).Should().ContainSingle();
    }

    [Theory]
    [InlineData("0193a8c4-5f1e-7b2a-9c3d-4e5f6a7b8c9d")] // well formed, but no watchlist has it
    [InlineData("00000000-0000-0000-0000-000000000000")] // no shortcut: it reaches the database and matches nothing
    [InlineData("not-a-guid")] // never reaches the action: the route's guid constraint
    public async Task RemoveStock_WithAWatchlistIdThatMatchesNothing_Returns404(string watchlistId)
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();

        // Act
        var response = await browser.SubmitAsync(
            WatchlistsUrl,
            $"/watchlists/{watchlistId}/stocks/{Guid.NewGuid()}/remove",
            new Dictionary<string, string?> { ["symbol"] = "AAPL" });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RemoveStock_WithoutAntiforgeryToken_Returns400AndKeepsTheStock()
    {
        // Arrange
        var (browser, id, stocks) = await WatchlistWithStocksAsync("Alpha Industries");

        // Act: as a form on another site would post, with the visitor's cookie but no token
        var response = await browser.PostWithoutTokenAsync(
            RemoveUrl(id, stocks[0].StockListingId), SymbolField(stocks[0]));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        StockRows(await ReadOkPageAsync(browser, DetailsUrl(id))).Should().ContainSingle();
    }

    [Fact]
    public async Task RemoveStock_WhenSignedOut_RedirectsToLoginAndKeepsTheStock()
    {
        // Arrange
        var (owner, id, stocks) = await WatchlistWithStocksAsync("Alpha Industries");
        var visitor = _factory.CreateBrowser();

        // Act: no token either; authorization runs before MVC's antiforgery filter, so this is a redirect, not a 400
        var response = await visitor.PostWithoutTokenAsync(
            RemoveUrl(id, stocks[0].StockListingId), SymbolField(stocks[0]));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        PathAndQuery(response).Should().StartWith("/account/login?ReturnUrl=");
        StockRows(await ReadOkPageAsync(owner, DetailsUrl(id))).Should().ContainSingle();
    }

    #endregion

    #region Helpers

    /// <summary>A stock seeded for a test: the symbol its row shows and the listing id its form posts.</summary>
    private sealed record Stock(string Symbol, Guid StockListingId);

    /// <summary>
    /// A row's remove form as the page renders it: where and how it posts, the symbol it sends, its button's text, and
    /// whether the form tag helper added the antiforgery token.
    /// </summary>
    private sealed record RemoveForm(string Action, string Method, string Symbol, string Button, bool HasToken);

    /// <summary>
    /// A browser signed in as a new account, with one watchlist holding a stock for each company name. The made-up
    /// symbols start A, B, C… so the list's order is the order of <paramref name="companyNames"/>.
    /// </summary>
    private async Task<(HttpClient Browser, Guid Id, List<Stock> Stocks)> WatchlistWithStocksAsync(
        params string[] companyNames)
    {
        var browser = await _factory.SignedInBrowserAsync();
        var id = await CreateWatchlistAndGetIdAsync(browser, "Long-term holds");
        var symbols = companyNames.Select((_, i) => $"{(char)('A' + i)}{UniqueSuffix()}").ToList();
        var seeded = await _factory.AddStocksAsync(id,
            symbols.Select((symbol, i) => (Symbol: symbol, Mic: "XNAS", CompanyName: companyNames[i])).ToArray());

        return (browser, id, symbols.Select(symbol => new Stock(symbol, seeded[symbol].StockListingId)).ToList());
    }

    private static string DetailsUrl(Guid id) => $"/watchlists/{id}";

    private static string RemoveUrl(Guid id, Guid stockListingId) => $"/watchlists/{id}/stocks/{stockListingId}/remove";

    private static Dictionary<string, string?> SymbolField(Stock stock) => new() { ["symbol"] = stock.Symbol };

    /// <summary>Submits a row's remove form as the browser does: the page's token and the row's hidden symbol.</summary>
    private static Task<HttpResponseMessage> SubmitRemoveAsync(HttpClient browser, Guid id, Stock stock) =>
        browser.SubmitAsync(DetailsUrl(id), RemoveUrl(id, stock.StockListingId), SymbolField(stock));

    /// <summary>The remove forms on a watchlist's page, in page order.</summary>
    private static List<RemoveForm> RemoveForms(string page) =>
        Regex.Matches(page, "<form([^>]*)>(.*?)</form>", RegexOptions.Singleline)
            .Select(form => (Tag: form.Groups[1].Value, Body: form.Groups[2].Value))
            .Where(form => AttributeOf(form.Tag, "action").EndsWith("/remove", StringComparison.Ordinal))
            .Select(form => new RemoveForm(
                Action: AttributeOf(form.Tag, "action"),
                Method: AttributeOf(form.Tag, "method"),
                Symbol: AttributeOf(Regex.Match(form.Body, "<input[^>]*name=\"symbol\"[^>]*>").Value, "value"),
                Button: TextOf(Regex.Match(form.Body, "<button[^>]*>(.*?)</button>", RegexOptions.Singleline)
                    .Groups[1].Value),
                HasToken: form.Body.Contains($"name=\"{HtmlForms.TokenField}\"", StringComparison.Ordinal)))
            .ToList();

    /// <summary>An attribute's value in a tag, or empty when the tag doesn't have it.</summary>
    private static string AttributeOf(string tag, string name) =>
        Regex.Match(tag, $"\\s{name}=\"([^\"]*)\"").Groups[1].Value;

    #endregion
}
