using FluentAssertions;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.IntegrationTests.Fixtures;
using System.Net;
using System.Text.Json;

namespace StockMarket.IntegrationTests.Web;

/// <summary>
/// The JSON endpoint stock-chart.js calls, through the whole pipeline: routing, [ApiController] validation,
/// ProblemDetails, the status-code pages and the JSON serializer.
/// </summary>
public sealed class StockHistoryApiTests : IClassFixture<StockMarketWebFactory>
{
    private const string AppleHistory = "/api/stocks/XNAS/AAPL/history";

    private readonly StockMarketWebFactory _factory;
    private readonly HttpClient _client;

    public StockHistoryApiTests(StockMarketWebFactory factory)
    {
        _factory = factory;
        _factory.ResetFakes();
        _client = factory.CreateClient();
    }

    #region 200

    [Fact]
    public async Task Get_ListedStock_Returns200JsonInTheShapeTheChartReads()
    {
        // Arrange
        ArrangeApple();

        // Act
        var response = await _client.GetAsync($"{AppleHistory}?range=3M&adjusted=true");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");

        // GetProperty is case-sensitive, so these also pin the camelCase names stock-chart.js reads.
        using var json = await ReadJsonAsync(response);
        var root = json.RootElement;
        root.GetProperty("currency").GetString().Should().Be("USD");
        root.GetProperty("adjusted").GetBoolean().Should().BeTrue();
        root.GetProperty("provider").GetString().Should().Be("Fake");

        var bars = root.GetProperty("bars").EnumerateArray().ToList();
        bars.Should().HaveCount(2);
        bars[0].GetProperty("time").GetString().Should().Be("2026-11-27");
        bars[0].GetProperty("open").GetDecimal().Should().Be(272.90m);
        bars[0].GetProperty("high").GetDecimal().Should().Be(276.00m);
        bars[0].GetProperty("low").GetDecimal().Should().Be(272.15m);
        bars[0].GetProperty("close").GetDecimal().Should().Be(275.73m);
        bars[0].GetProperty("volume").GetInt64().Should().Be(22_900_000);
        bars[1].GetProperty("time").GetString().Should().Be("2026-11-30");
    }

    [Fact]
    public async Task Get_WithoutQuery_AsksForAboutAMonthOfAdjustedDailyBars()
    {
        // Arrange
        ArrangeApple();

        // Act
        var response = await _client.GetAsync(AppleHistory);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var request = _factory.History.Requests.Should().ContainSingle().Subject;
        request.Interval.Should().Be(HistoricalPriceInterval.OneDay);
        request.Adjustment.Should().Be(PriceAdjustmentMode.SplitDividendAndSpinOffAdjusted);

        // The app runs on the real clock here, so check the window's length, not its ends:
        // 28 to 31 days plus part of today, give or take a daylight-saving hour.
        (request.ToUtc - request.FromUtc).Should()
            .BeGreaterThan(TimeSpan.FromDays(27)).And
            .BeLessThan(TimeSpan.FromDays(33));
    }

    [Fact]
    public async Task Get_WithAdjustedFalse_ReturnsAsTradedPrices()
    {
        // Arrange
        ArrangeApple();

        // Act
        var response = await _client.GetAsync($"{AppleHistory}?adjusted=false");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _factory.History.Requests.Should().ContainSingle().Which.Adjustment.Should().Be(PriceAdjustmentMode.Raw);
        using var json = await ReadJsonAsync(response);
        json.RootElement.GetProperty("adjusted").GetBoolean().Should().BeFalse();
    }

    #endregion

    #region 400

    [Theory]
    [InlineData("range=2Y")]
    [InlineData("range=1m")]     // [AllowedValues] compares exactly, so case matters
    [InlineData("range=")]       // binds as null, and a non-nullable string is implicitly required
    [InlineData("adjusted=abc")]
    public async Task Get_WithAnInvalidQuery_Returns400ProblemWithoutCallingTheProvider(string query)
    {
        // Arrange: the listing exists, so only validation can stop this request
        ArrangeApple();

        // Act
        var response = await _client.GetAsync($"{AppleHistory}?{query}");

        // Assert: [ApiController] answers before the action runs
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        _factory.History.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Get_WithAnUnknownRange_SaysWhichRangesAreAllowed()
    {
        // Act
        var response = await _client.GetAsync($"{AppleHistory}?range=2Y");

        // Assert: ValidationProblemDetails lists messages per field; the field key's casing isn't part of the contract
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var json = await ReadJsonAsync(response);
        var messages = json.RootElement.GetProperty("errors")
            .EnumerateObject()
            .SelectMany(field => field.Value.EnumerateArray())
            .Select(message => message.GetString());
        messages.Should().Contain("Range must be 1M, 3M, 1Y or 5Y.");
    }

    #endregion

    #region 404

    [Theory]
    [InlineData("/api/stocks/XNAS/ZZZZ/history")] // not listed
    [InlineData("/api/stocks/XLON/VOD/history")]  // not a supported exchange
    [InlineData("/api/stocks/XNAS/A!B/history")]  // not a ticker
    public async Task Get_WhenThereIsNoSuchListing_Returns404ProblemJsonNotTheErrorPage(string url)
    {
        // Arrange: the catalogue has a listing, just not these
        ArrangeApple();

        // Act
        var response = await _client.GetAsync(url);

        // Assert: an empty 404 would be swapped for the HTML error page, and fetch() would get markup
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        using var json = await ReadJsonAsync(response);
        json.RootElement.GetProperty("status").GetInt32().Should().Be(404);
    }

    #endregion

    #region 503

    [Theory]
    [InlineData(MarketDataFailureReason.RateLimited)]
    [InlineData(MarketDataFailureReason.Unavailable)]
    public async Task Get_WhenProviderFails_Returns503ProblemJsonWithADetail(MarketDataFailureReason reason)
    {
        // Arrange
        ArrangeApple();
        _factory.History.Failure = new MarketDataUnavailableException("Fake", reason, "Bars endpoint is down.");

        // Act
        var response = await _client.GetAsync(AppleHistory);

        // Assert: the chart shows the detail in its error message
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        using var json = await ReadJsonAsync(response);
        json.RootElement.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace();
    }

    #endregion

    #region Helpers

    /// <summary>Apple on Nasdaq verifies and has two winter bars. The fake echoes whichever adjustment is asked for.</summary>
    private void ArrangeApple()
    {
        var listing = _factory.Listings.Add("AAPL", SupportedExchanges.Nasdaq, name: "APPLE INC");

        _factory.History.Set(new HistoricalPriceSeries(
            listing.Stock,
            listing.Currency,
            HistoricalPriceInterval.OneDay,
            PriceAdjustmentMode.Raw,
            Provider: "Fake",
            MarketDataFeed.Sip,
            Bars:
            [
                new(new DateTimeOffset(2026, 11, 27, 5, 0, 0, TimeSpan.Zero), 272.90m, 276.00m, 272.15m, 275.73m, 22_900_000),
                new(new DateTimeOffset(2026, 11, 30, 5, 0, 0, TimeSpan.Zero), 276.10m, 279.50m, 275.60m, 278.85m, 41_300_000)
            ]));
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    #endregion
}
