using FluentAssertions;
using StockMarket.IntegrationTests.Fixtures;
using StockMarket.IntegrationTests.Helpers;
using System.Net;
using static StockMarket.IntegrationTests.Helpers.WatchlistPages;

namespace StockMarket.IntegrationTests.Web;

/// <summary>
/// The stock page while market data is down: a stock someone has added renders from the database, with its watchlist
/// menu and each section's own warning, and a stock nobody has added is still the 503 page.
/// </summary>
/// <remarks>
/// On the database-backed factory because the fallback reads stored listings. <see cref="StockDetailsPageTests"/> runs
/// without a database, so it has no catalogue-down test.
/// </remarks>
[Collection(DatabaseWebCollection.Name)]
public sealed class StockDetailsFallbackTests
{
    private readonly DatabaseWebFactory _factory;

    public StockDetailsFallbackTests(DatabaseWebFactory factory)
    {
        _factory = factory;
        _factory.ResetFakes();
    }

    #region A stored stock

    [Fact]
    public async Task Get_StoredStockWhileMarketDataIsDown_RendersItsPageFromTheDatabase()
    {
        // Arrange
        var (browser, symbol) = await StoredStockWithMarketDataDownAsync();

        // Act
        var response = await browser.GetAsync(StockUrl(symbol, "XNAS"));

        // Assert: a 200 named from the stored company, where this used to be the 503 page
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.ReadPageAsync()).Should().Contain($"<title>Beta Holdings ({symbol})");
    }

    [Fact]
    public async Task Get_StoredStockWhileMarketDataIsDown_KeepsTheWatchlistMenu()
    {
        // Arrange
        var (browser, symbol) = await StoredStockWithMarketDataDownAsync();

        // Act
        var page = await ReadOkPageAsync(browser, StockUrl(symbol, "XNAS"));

        // Assert
        WatchlistMenuButton(page).Should().Be("In 1 watchlist");
        MarkedWatchlists(page).Should().Equal("Tech (already added)");
    }

    [Fact]
    public async Task Get_StoredStockWhileMarketDataIsDown_SaysWhichSectionsAreUnavailable()
    {
        // Arrange
        var (browser, symbol) = await StoredStockWithMarketDataDownAsync();

        // Act
        var page = await ReadOkPageAsync(browser, StockUrl(symbol, "XNAS"));

        // Assert: each section's own message, since the page has no banner of its own
        page.Should().Contain("The latest price isn't available right now. Try again in a minute.");
        page.Should().Contain("Company details aren't available right now.");
    }

    #endregion

    #region A stock nobody has added

    [Fact]
    public async Task Get_UnstoredStockWhileMarketDataIsDown_Returns503WithARetryLink()
    {
        // Arrange: listed, but nobody has added it, so nothing is stored to show instead
        var visitor = _factory.CreateBrowser();
        var symbol = NewSymbol();
        var stockUrl = _factory.ListInCatalogue(symbol, "XNAS", "Gamma Corp");
        _factory.FailAllMarketData();

        // Act
        var response = await visitor.GetAsync(stockUrl);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var page = await response.ReadPageAsync();
        page.Should().Contain("Try again");
        page.Should().Contain($"href=\"{stockUrl}\"");
    }

    #endregion

    #region Helpers

    /// <summary>
    /// A signed-in user whose "Tech" watchlist holds a new stock named "Beta Holdings", so its listing is stored, then
    /// every market-data fake failing, as in a Finnhub outage. Returns the user's browser and the stock's symbol.
    /// </summary>
    private async Task<(HttpClient Browser, string Symbol)> StoredStockWithMarketDataDownAsync()
    {
        var (browser, id) = await _factory.SignedInWithWatchlistAsync("Tech");
        var symbol = NewSymbol();
        await _factory.AddStocksAsync(id, (symbol, "XNAS", "Beta Holdings"));
        _factory.FailAllMarketData();
        return (browser, symbol);
    }

    #endregion
}
