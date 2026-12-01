using FluentAssertions;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.ValueObjects;
using StockMarket.IntegrationTests.Fixtures;
using System.Net;


namespace StockMarket.IntegrationTests.Web;

public sealed class StockSearchPageTests : IClassFixture<StockMarketWebFactory>
{
    private readonly StockMarketWebFactory _factory;
    private readonly HttpClient _client;

    public StockSearchPageTests(StockMarketWebFactory factory)
    {
        _factory = factory;
        _factory.ResetFakes();
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Get_WithoutQuery_RendersLandingWithExampleSearches()
    {
        // Act
        var response = await _client.GetAsync("/stocks");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("href=\"/stocks?q=AAPL\"");
    }

    [Fact]
    public async Task Get_WithQuery_LinksOnlyVerifiedListingsAndHidesTheNavbarSearch()
    {
        // Arrange
        _factory.Search.Results =
        [
            new StockSearchResult(new TickerSymbol("AAPL"), "APPLE INC", null, null, "Common Stock"),
            new StockSearchResult(new TickerSymbol("AAPL.SW"), "APPLE INC", null, null, "Common Stock")
        ];
        _factory.Listings.Add("AAPL", SupportedExchanges.Nasdaq);

        // Act
        var response = await _client.GetAsync("/stocks?q=apple");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("href=\"/stocks/XNAS/AAPL\"");
        html.Should().NotContain("AAPL.SW");
        html.Should().NotContain("id=\"nav-stock-search\"");
    }

    [Fact]
    public async Task Get_WithTooLongQuery_ShowsTheFieldErrorWithoutSearching()
    {
        // Arrange: if the provider were called, the page would be a 503
        _factory.Search.Failure = new MarketDataUnavailableException(
            "Fake", MarketDataFailureReason.Unavailable, "Should not be called.");

        // Act
        var response = await _client.GetAsync("/stocks?q=" + new string('a', 101));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("Keep searches to 100 characters or fewer.");
    }

    [Fact]
    public async Task Get_WhenProviderIsUnavailable_Returns503WithARetryLink()
    {
        // Arrange
        _factory.Search.Failure = new MarketDataUnavailableException(
            "Fake", MarketDataFailureReason.Unavailable, "Provider returned 503.");

        // Act
        var response = await _client.GetAsync("/stocks?q=apple");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("Try again");
        html.Should().Contain("href=\"/stocks?q=apple\"");
    }
}
