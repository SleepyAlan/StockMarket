using FluentAssertions;
using System.Globalization;
using System.Net;
using System.Text;
using System.Web;
using Microsoft.Extensions.Logging.Abstractions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.StockMarketData.Alpaca;
using StockMarket.Infrastructure.StockMarketData.Alpaca.Providers;
using StockMarket.Infrastructure.Tests.Helpers;

namespace StockMarket.Infrastructure.Tests.StockMarketData.Alpaca;

public sealed class AlpacaHistoricalPriceProviderTests
{
    // Monday 30 Nov 2026, 21:00 UTC (4 PM ET): the "current time" for every test.
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 21, 0, 0, TimeSpan.Zero);

    private static readonly VerifiedStockListing Aapl = new(
        new StockReference(new TickerSymbol("AAPL"), new ExchangeCode("XNAS")),
        new CurrencyCode("USD"), "AAPL", "Finnhub");

    private readonly List<Uri> _requests = [];

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    #region Test helpers

    private AlpacaHistoricalPriceProvider CreateSut(Func<int, string> pageJson)
    {
        var handler = new StubHttpMessageHandler(request =>
        {
            _requests.Add(request.RequestUri!);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(pageJson(_requests.Count), Encoding.UTF8, "application/json")
            };
        });

        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://data.alpaca.markets/v2/") };

        return new AlpacaHistoricalPriceProvider(
            new AlpacaClient(httpClient),
            new FixedTimeProvider(Now),
            NullLogger<AlpacaHistoricalPriceProvider>.Instance);
    }

    private static HistoricalPriceRequest Request(
        DateTimeOffset from,
        DateTimeOffset to,
        VerifiedStockListing? listing = null,
        PriceAdjustmentMode adjustment = PriceAdjustmentMode.Raw) =>
        new(listing ?? Aapl, from, to, HistoricalPriceInterval.OneDay, adjustment);

    private static string Bars(string? nextPageToken, params string[] timestamps)
    {
        var bars = timestamps.Select(t => $$"""{ "t": "{{t}}", "o": 10, "h": 12, "l": 9, "c": 11, "v": 1000 }""");
        string token = nextPageToken is null ? "null" : $"\"{nextPageToken}\"";
        return $$"""{ "symbol": "AAPL", "bars": [{{string.Join(",", bars)}}], "next_page_token": {{token}} }""";
    }

    private static string QueryValue(Uri uri, string name) => HttpUtility.ParseQueryString(uri.Query)[name]!;

    #endregion

    [Fact]
    public async Task WhenTheRangeEndsWithinTheSipDelay_TrimsTheEndInsteadOfFailing()
    {
        // Arrange
        var sut = CreateSut(_ => Bars(null));

        // Act
        await sut.GetHistoricalPricesAsync(Request(Now.AddMonths(-1), Now));

        // Assert
        var end = DateTimeOffset.Parse(QueryValue(_requests.Single(), "end"), CultureInfo.InvariantCulture);
        end.Should().Be(Now - AlpacaHistoricalPriceProvider.SipDelay);
    }

    [Fact]
    public async Task WhenTheWholeRangeIsTooRecent_ReturnsAnEmptySeriesWithoutCallingAlpaca()
    {
        // Arrange
        var sut = CreateSut(_ => throw new InvalidOperationException("Alpaca should not be called."));

        // Act
        var series = await sut.GetHistoricalPricesAsync(Request(Now.AddMinutes(-10), Now));

        // Assert
        series.Should().NotBeNull();
        series!.Bars.Should().BeEmpty();
        _requests.Should().BeEmpty();
    }

    [Fact]
    public async Task TakesTheCurrencyFromTheListingAndMapsTheBars()
    {
        // Arrange: a CAD listing proves the currency comes from the listing, not a default
        var listing = Aapl with { Currency = new CurrencyCode("CAD") };
        var sut = CreateSut(_ => Bars(null, "2026-11-27T05:00:00Z"));

        // Act
        var series = await sut.GetHistoricalPricesAsync(Request(Now.AddMonths(-1), Now, listing));

        // Assert
        series!.Currency.Should().Be(new CurrencyCode("CAD"));
        series.Stock.Should().Be(listing.Stock);
        series.Provider.Should().Be(AlpacaClient.ProviderName);
        var bar = series.Bars.Should().ContainSingle().Subject;
        bar.TimestampUtc.Should().Be(new DateTimeOffset(2026, 11, 27, 5, 0, 0, TimeSpan.Zero));
        bar.Close.Should().Be(11m);
        bar.Volume.Should().Be(1000);
    }

    [Fact]
    public async Task SendsTheTimeframeAdjustmentFeedAndPageSize()
    {
        // Arrange
        var sut = CreateSut(_ => Bars(null));

        // Act
        await sut.GetHistoricalPricesAsync(
            Request(Now.AddYears(-5), Now, adjustment: PriceAdjustmentMode.SplitDividendAndSpinOffAdjusted));

        // Assert
        var uri = _requests.Single();
        uri.AbsolutePath.Should().Be("/v2/stocks/AAPL/bars");
        QueryValue(uri, "timeframe").Should().Be("1Day");
        QueryValue(uri, "adjustment").Should().Be("all");
        QueryValue(uri, "feed").Should().Be("sip");
        QueryValue(uri, "limit").Should().Be(AlpacaHistoricalPriceProvider.PageSize.ToString());
    }

    [Fact]
    public async Task FollowsTheNextPageToken()
    {
        // Arrange
        var sut = CreateSut(page => page == 1
            ? Bars("page-2", "2026-11-02T05:00:00Z")
            : Bars(null, "2026-11-03T05:00:00Z"));

        // Act
        var series = await sut.GetHistoricalPricesAsync(Request(Now.AddMonths(-1), Now));

        // Assert
        _requests.Should().HaveCount(2);
        QueryValue(_requests[1], "page_token").Should().Be("page-2");
        series!.Bars.Should().HaveCount(2);
    }

    [Fact]
    public async Task StopsAfterMaxPagesAndKeepsWhatItHas()
    {
        // Arrange: Alpaca always says there's another page
        var sut = CreateSut(page => Bars($"page-{page + 1}", $"2026-11-{page + 1:00}T05:00:00Z"));

        // Act
        var series = await sut.GetHistoricalPricesAsync(Request(Now.AddMonths(-1), Now));

        // Assert
        _requests.Should().HaveCount(AlpacaHistoricalPriceProvider.MaxPages);
        series!.Bars.Should().HaveCount(AlpacaHistoricalPriceProvider.MaxPages);
    }

    [Fact]
    public async Task DropsBarsOutsideTheRequestedRange()
    {
        // Arrange
        var from = new DateTimeOffset(2026, 11, 2, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 11, 6, 0, 0, 0, TimeSpan.Zero);
        var sut = CreateSut(_ => Bars(null,
            "2026-11-01T05:00:00Z",   // before the start
            "2026-11-03T05:00:00Z",   // inside
            "2026-11-06T00:00:00Z")); // at the end, which is exclusive

        // Act
        var series = await sut.GetHistoricalPricesAsync(Request(from, to));

        // Assert
        series!.Bars.Should().ContainSingle()
            .Which.TimestampUtc.Should().Be(new DateTimeOffset(2026, 11, 3, 5, 0, 0, TimeSpan.Zero));
    }
}