using FluentAssertions;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.IntegrationTests.Fixtures;
using StockMarket.IntegrationTests.Helpers;
using System.Net;
using static StockMarket.IntegrationTests.Helpers.WatchlistPages;

namespace StockMarket.IntegrationTests.Web;

/// <summary>
/// The stock page's watchlist menu for a signed-in user, through the whole pipeline: the link when there are no
/// watchlists, one add form per watchlist, the watchlists that already hold the stock, posting the page's own form,
/// whose watchlists the menu shows, and a page whose quote and profile have failed. The signed-out link is in
/// <see cref="StockDetailsPageTests"/>, which runs without a database.
/// </summary>
[Collection(DatabaseWebCollection.Name)]
public sealed class StockDetailsWatchlistMenuTests
{
    private readonly DatabaseWebFactory _factory;

    public StockDetailsWatchlistMenuTests(DatabaseWebFactory factory)
    {
        _factory = factory;
        _factory.ResetFakes();
    }

    #region What the menu offers

    [Fact]
    public async Task Get_WithNoWatchlists_LinksToCreateOneInsteadOfAMenu()
    {
        // Arrange
        var browser = await _factory.SignedInBrowserAsync();
        var stockUrl = _factory.ListInCatalogue(NewSymbol(), "XNAS", "Alpha Industries Inc");

        // Act
        var page = await ReadOkPageAsync(browser, stockUrl);

        // Assert
        LinksNamed(page, "Create a watchlist").Should().Equal(WatchlistsUrl);
        WatchlistMenuButton(page).Should().BeNull();
        AddForms(page).Should().BeEmpty();
    }

    [Fact]
    public async Task Get_WithWatchlists_OffersOneAddFormPerWatchlistAToZ()
    {
        // Arrange: created out of order, and "alpha" would sort last if case counted
        var browser = await _factory.SignedInBrowserAsync();
        var gammaId = await CreateWatchlistAndGetIdAsync(browser, "Gamma");
        var alphaId = await CreateWatchlistAndGetIdAsync(browser, "alpha");
        var betaId = await CreateWatchlistAndGetIdAsync(browser, "Beta");
        var stockUrl = _factory.ListInCatalogue(NewSymbol(), "XNAS", "Beta Holdings");

        // Act
        var page = await ReadOkPageAsync(browser, stockUrl);

        // Assert
        WatchlistMenuButton(page).Should().Be("Add to watchlist");
        var forms = AddForms(page);
        forms.Select(form => form.Action).Should().Equal(AddUrl(alphaId), AddUrl(betaId), AddUrl(gammaId));
        forms.Select(form => form.ButtonText).Should().Equal("alpha", "Beta", "Gamma");
    }

    [Fact]
    public async Task Get_WithWatchlists_EachFormSendsTheStockAndTheWatchlistsNameWithAToken()
    {
        // Arrange
        var (browser, _) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Gamma Corp");

        // Act
        var page = await ReadOkPageAsync(browser, stockUrl);

        // Assert: the MIC and symbol choose the stock; the name is only for the alert
        var fields = AddForms(page).Should().ContainSingle().Which.Fields;
        fields["mic"].Should().Be("XNAS");
        fields["symbol"].Should().Be(symbol);
        fields["watchlistName"].Should().Be("Tech");
        fields.Should().ContainKey(HtmlForms.TokenField);
    }

    [Fact]
    public async Task Get_WhenAWatchlistHoldsTheStock_MarksItAndSaysSoOnTheButton()
    {
        // Arrange: Tech already holds the stock, seeded so its listing is stored; Energy doesn't
        var (browser, techId) = await _factory.SignedInWithWatchlistAsync("Tech");
        var energyId = await CreateWatchlistAndGetIdAsync(browser, "Energy");
        var symbol = NewSymbol();
        await _factory.AddStocksAsync(techId, (symbol, "XNAS", "Delta Inc"));
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Delta Inc");

        // Act
        var page = await ReadOkPageAsync(browser, stockUrl);

        // Assert: Tech is text, not a form, and screen readers hear why
        WatchlistMenuButton(page).Should().Be("In 1 watchlist");
        MarkedWatchlists(page).Should().Equal("Tech (already added)");
        AddForms(page).Should().ContainSingle().Which.Action.Should().Be(AddUrl(energyId));
    }

    [Fact]
    public async Task Get_WhenTheSameSymbolIsHeldOnAnotherExchange_DoesNotMarkIt()
    {
        // Arrange: Tech holds the symbol's NYSE listing; this is the Nasdaq listing's page
        var (browser, techId) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        await _factory.AddStocksAsync(techId, (symbol, "XNYS", "Epsilon Ltd"));
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Epsilon Ltd");

        // Act
        var page = await ReadOkPageAsync(browser, stockUrl);

        // Assert
        MarkedWatchlists(page).Should().BeEmpty();
        AddForms(page).Should().ContainSingle().Which.Action.Should().Be(AddUrl(techId));
    }

    #endregion

    #region Using it

    [Fact]
    public async Task AddForm_PostedAsTheBrowserSendsIt_AddsTheStockAndMarksIt()
    {
        // Arrange: the stock is listed, but nobody has added it yet
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Zeta Group");
        var form = AddForms(await ReadOkPageAsync(browser, stockUrl)).Should().ContainSingle().Subject;

        // Act: the form's own hidden fields, its token included, to its own action
        var response = await browser.PostAsync(form.Action, new FormUrlEncodedContent(form.Fields));

        // Assert: back on the stock page with the alert, and the menu now marks Tech
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(stockUrl);
        var page = await ReadOkPageAsync(browser, stockUrl);
        page.Should().Contain($"{symbol} added to “Tech”.");
        MarkedWatchlists(page).Should().Equal("Tech (already added)");
        StockRows(await ReadOkPageAsync(browser, DetailsUrl(id))).Should().ContainSingle()
            .Which.Href.Should().Be(stockUrl);
    }

    [Fact]
    public async Task Get_ShowsOnlyTheSignedInUsersWatchlists()
    {
        // Arrange: Alice's watchlist holds the stock; Bob's doesn't. Unique names, so a match can only be hers.
        var aliceList = $"Alice {UniqueSuffix()}";
        var (_, aliceId) = await _factory.SignedInWithWatchlistAsync(aliceList);
        var (bob, bobId) = await _factory.SignedInWithWatchlistAsync($"Bob {UniqueSuffix()}");
        var symbol = NewSymbol();
        await _factory.AddStocksAsync(aliceId, (symbol, "XNAS", "Theta Systems"));
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Theta Systems");

        // Act
        var page = await ReadOkPageAsync(bob, stockUrl);

        // Assert: neither Alice's watchlist nor her mark reaches Bob's menu
        page.Should().NotContain(aliceList);
        MarkedWatchlists(page).Should().BeEmpty();
        WatchlistMenuButton(page).Should().Be("Add to watchlist");
        AddForms(page).Should().ContainSingle().Which.Action.Should().Be(AddUrl(bobId));
    }

    [Fact]
    public async Task Get_WhenQuoteAndProfileFail_StillRendersTheMenu()
    {
        // Arrange: the catalogue answers, so the page renders; its quote and profile don't
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var stockUrl = _factory.ListInCatalogue(NewSymbol(), "XNAS", "Iota Labs");
        var down = new MarketDataUnavailableException("Fake", MarketDataFailureReason.Unavailable, "Provider is down.");
        _factory.Quotes.Failure = down;
        _factory.Profiles.Failure = down;

        // Act
        var page = await ReadOkPageAsync(browser, stockUrl);

        // Assert
        page.Should().Contain("The latest price isn't available right now.");
        AddForms(page).Should().ContainSingle().Which.Action.Should().Be(AddUrl(id));
    }

    #endregion
}
