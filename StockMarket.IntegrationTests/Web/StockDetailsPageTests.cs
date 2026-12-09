using FluentAssertions;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.ValueObjects;
using StockMarket.IntegrationTests.Fixtures;
using System.Net;
using static StockMarket.IntegrationTests.Helpers.WatchlistPages;

namespace StockMarket.IntegrationTests.Web;

public sealed class StockDetailsPageTests : IClassFixture<StockMarketWebFactory>
{
    private static readonly CurrencyCode Usd = new("USD");

    private readonly StockMarketWebFactory _factory;
    private readonly HttpClient _client;

    public StockDetailsPageTests(StockMarketWebFactory factory)
    {
        _factory = factory;
        _factory.ResetFakes();
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Get_ListedStock_RendersHeaderQuoteAndAbout()
    {
        // Arrange
        ArrangeApple();

        // Act
        var response = await _client.GetAsync("/stocks/XNAS/AAPL");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await ReadDecodedAsync(response);
        html.Should().Contain("<title>Apple Inc (AAPL)");
        html.Should().Contain("$278.85");
        html.Should().Contain("+3.12 (+1.13%)");
        html.Should().Contain("Nasdaq (XNAS)");
        html.Should().Contain("href=\"https://www.apple.com/\"");
    }

    [Fact]
    public async Task Get_ListedStock_PointsThePriceChartAtTheHistoryApi()
    {
        // Arrange
        ArrangeApple();

        // Act
        var response = await _client.GetAsync("/stocks/XNAS/AAPL");

        // Assert: stock-chart.js fetches data-url, so a renamed action or route would break the chart with no test failing
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await ReadDecodedAsync(response);
        html.Should().Contain("data-url=\"/api/stocks/XNAS/AAPL/history\"");
        html.Should().Contain("src=\"/js/stock-chart."); // a version or fingerprint follows
    }

    [Fact]
    public async Task Get_WhenQuoteFails_RendersTheRestWithAWarning()
    {
        // Arrange
        ArrangeApple();
        _factory.Quotes.Failure = new MarketDataUnavailableException(
            "Fake", MarketDataFailureReason.Unavailable, "Quote endpoint is down.");

        // Act
        var response = await _client.GetAsync("/stocks/XNAS/AAPL");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await ReadDecodedAsync(response);
        html.Should().Contain("The latest price isn't available right now.");
        html.Should().Contain("Nasdaq (XNAS)");
        html.Should().NotContain("$278.85");
    }

    [Fact]
    public async Task Get_UnknownSymbol_Returns404WithASearchForm()
    {
        // Arrange: the catalogue has a listing, just not this one
        _factory.Listings.Add("AAPL", SupportedExchanges.Nasdaq);

        // Act
        var response = await _client.GetAsync("/stocks/XNAS/ZZZZ");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var html = await ReadDecodedAsync(response);
        html.Should().Contain("No listing for ZZZZ on Nasdaq");
        html.Should().Contain("id=\"page-stock-search\"");
        html.Should().NotContain("id=\"nav-stock-search\""); // one search box per page
    }

    [Fact]
    public async Task Get_MalformedSymbol_Returns404InsteadOfAnError()
    {
        // Act: '!' can't appear in a ticker, so TickerSymbol's constructor would throw if nothing caught it
        var response = await _client.GetAsync("/stocks/XNAS/A!B");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var html = await ReadDecodedAsync(response);
        html.Should().Contain("No listing for A!B on Nasdaq");
    }

    [Fact]
    public async Task Get_WhenListingCannotBeVerified_Returns503WithARetryLink()
    {
        // Arrange
        _factory.Listings.Failure = new MarketDataUnavailableException(
            "Fake", MarketDataFailureReason.RateLimited, "Provider returned 429.");

        // Act
        var response = await _client.GetAsync("/stocks/XNAS/AAPL");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var html = await ReadDecodedAsync(response);
        html.Should().Contain("Try again");
        html.Should().Contain("href=\"/stocks/XNAS/AAPL\"");
    }

    [Fact]
    public async Task Get_DottedSymbol_RendersTheDetailsPage()
    {
        // Arrange: a catalogue entry only, so the profile and quote come back Missing
        _factory.Listings.Add("BRK.B", SupportedExchanges.Nyse, name: "BERKSHIRE HATHAWAY INC-CL B");

        // Act
        var response = await _client.GetAsync("/stocks/XNYS/BRK.B");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await ReadDecodedAsync(response);
        html.Should().Contain("BERKSHIRE HATHAWAY INC-CL B");
        html.Should().Contain("No company profile for this listing.");
    }

    [Fact]
    public async Task Get_WhenSignedOut_OffersLogInToAddInsteadOfAMenu()
    {
        // Arrange
        ArrangeApple();

        // Act: this factory has no database, so the page mustn't read watchlists for a visitor
        var response = await _client.GetAsync("/stocks/XNAS/AAPL");

        // Assert: logging in comes back to this page
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await ReadDecodedAsync(response);
        LinksNamed(html, "Log in to add").Should().Equal("/account/login?returnUrl=%2Fstocks%2FXNAS%2FAAPL");
        WatchlistMenuButton(html).Should().BeNull();
        AddForms(html).Should().BeEmpty();
    }

    #region Helpers

    private void ArrangeApple()
    {
        var listing = _factory.Listings.Add("AAPL", SupportedExchanges.Nasdaq, name: "APPLE INC");

        _factory.Profiles.Set(new CompanyProfileResult(
            listing.Stock, "Apple Inc", CountryCode: "US", Industry: "Technology", Sector: null, Description: null,
            WebsiteUrl: "https://www.apple.com/", LogoUrl: null, IpoDate: new DateOnly(1980, 12, 12)));

        _factory.Quotes.Set(new StockQuote(
            listing.Stock,
            Price: new Money(278.85m, Usd),
            PreviousClose: new Money(275.73m, Usd),
            AtThisTimeUtc: new DateTimeOffset(2026, 11, 28, 18, 0, 0, TimeSpan.Zero),
            Provider: "Fake",
            Delay: MarketDataDelay.Unknown));
    }

    // Razor HTML-encodes '+', apostrophes and non-ASCII characters such as '·', so compare decoded text.
    private static async Task<string> ReadDecodedAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    #endregion
}
