using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Logging;
using Moq;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Features.Stocks.GetHistoricalPrices;
using StockMarket.Web.Controllers.Api;
using StockMarket.Web.Models.Stocks;
using StockMarket.Web.Tests.Helpers;
using System.Globalization;
using static StockMarket.Web.Tests.Builders.PriceHistoryTestData;
using static StockMarket.Web.Tests.Builders.StockDetailsTestData;

namespace StockMarket.Web.Tests.Controller;

public sealed class StockHistoryControllerTests
{
    // 01:00 UTC on Dec 3, 2026 is 8:00 PM on Dec 2 in New York (EST, UTC-5).
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 1, 0, 0, TimeSpan.Zero);

    // The details page's sentences (ListingErrorViewModel.Unavailable). stock-chart.js shows the detail as the whole message.
    private const string BusyMessage = "Stock data is busy right now. Wait a minute and try again.";
    private const string ProviderDownMessage =
        "Stock data is temporarily unavailable because the market-data provider isn't responding. Try again in a minute.";

    private readonly Mock<IStockListingMetadataProvider> _listingProviderMock = new();
    private readonly Mock<IHistoricalPriceProvider> _historyProviderMock = new();
    private readonly List<HistoricalPriceRequest> _requests = [];
    private readonly ListLogger<StockHistoryController> _logger = new();
    private readonly StockHistoryController _sut;

    public StockHistoryControllerTests()
    {
        // Nothing resolves unless a test arranges a listing, and the provider has no series unless a test sets one.
        _listingProviderMock
            .Setup(x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VerifiedStockListing?)null);
        ProviderReturns(null);

        // The real handler over mocked providers, so the controller is tested with what it actually calls.
        var handler = new GetHistoricalPricesHandler(_listingProviderMock.Object, _historyProviderMock.Object);
        _sut = new StockHistoryController(handler, new FixedTimeProvider(Now), _logger);
    }

    #region What it asks for

    [Theory]
    [InlineData("1M", "2026-11-02T05:00:00Z")]
    [InlineData("3M", "2026-09-02T04:00:00Z")]
    [InlineData("1Y", "2025-12-02T05:00:00Z")]
    [InlineData("5Y", "2021-12-02T05:00:00Z")]
    public async Task History_AsksForDailyBarsFromTheRangesStartUntilNow(string range, string expectedFromUtc)
    {
        // Arrange
        ArrangeApple();

        // Act
        await _sut.History("XNAS", "AAPL", Input(range), CancellationToken.None);

        // Assert
        var request = _requests.Should().ContainSingle().Subject;
        request.FromUtc.Should().Be(DateTimeOffset.Parse(expectedFromUtc, CultureInfo.InvariantCulture));
        request.ToUtc.Should().Be(Now);
        request.Interval.Should().Be(HistoricalPriceInterval.OneDay);
    }

    [Theory]
    [InlineData(true, PriceAdjustmentMode.SplitDividendAndSpinOffAdjusted)]
    [InlineData(false, PriceAdjustmentMode.Raw)]
    public async Task History_AsksForAdjustedOrAsTradedPrices(bool adjusted, PriceAdjustmentMode expected)
    {
        // Arrange
        ArrangeApple();

        // Act
        await _sut.History("XNAS", "AAPL", Input(adjusted: adjusted), CancellationToken.None);

        // Assert
        _requests.Should().ContainSingle().Which.Adjustment.Should().Be(expected);
    }

    [Fact]
    public async Task History_WhenRouteValuesAreLowercase_ResolvesTheUppercaseListing()
    {
        // Arrange
        ArrangeApple();

        // Act
        await _sut.History("xnas", "aapl", Input(), CancellationToken.None);

        // Assert
        _listingProviderMock.Verify(
            x => x.ResolveAsync(Stock("AAPL", "XNAS"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task History_PassesTheCancellationTokenToBothProviders()
    {
        // Arrange: the script aborts a request when the range changes, and that should stop the Alpaca call too
        using var cts = new CancellationTokenSource();
        var listing = ArrangeApple();

        // Act
        await _sut.History("XNAS", "AAPL", Input(), cts.Token);

        // Assert
        _listingProviderMock.Verify(x => x.ResolveAsync(listing.Stock, cts.Token), Times.Once);
        _historyProviderMock.Verify(
            x => x.GetHistoricalPricesAsync(It.IsAny<HistoricalPriceRequest>(), cts.Token), Times.Once);
    }

    #endregion

    #region Found

    [Fact]
    public async Task History_WhenBarsLoad_Returns200WithTheMappedSeries()
    {
        // Arrange
        ArrangeApple(Series(bars: ThreeDays()));

        // Act
        var result = await _sut.History("XNAS", "AAPL", Input(), CancellationToken.None);

        // Assert
        var response = UnwrapOk(result);
        response.Currency.Should().Be("USD");
        response.Adjusted.Should().BeTrue();
        response.Provider.Should().Be("Alpaca");
        response.Bars.Select(bar => bar.Time).Should().Equal("2026-11-25", "2026-11-27", "2026-11-30");
    }

    [Fact]
    public async Task History_WhenTheRangeHasNoBars_Returns200WithAnEmptyList()
    {
        // Arrange: the provider answered, just with nothing in the window (a listing that started trading today, say)
        ArrangeApple(Series(bars: []));

        // Act
        var result = await _sut.History("XNAS", "AAPL", Input(), CancellationToken.None);

        // Assert
        UnwrapOk(result).Bars.Should().BeEmpty();
    }

    #endregion

    #region Not found

    [Theory]
    [InlineData("XNAS", "A!B")]  // not a ticker
    [InlineData("XN-S", "AAPL")] // not a MIC
    [InlineData("XLON", "VOD")]  // well formed, but not a supported exchange
    public async Task History_WhenRouteIsNotASupportedListing_Returns404WithoutVerifying(string mic, string symbol)
    {
        // Act
        var result = await _sut.History(mic, symbol, Input(), CancellationToken.None);

        // Assert
        StatusCodeOf(result).Should().Be(StatusCodes.Status404NotFound);
        _listingProviderMock.Verify(
            x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task History_WhenSymbolIsNotListed_Returns404WithoutAskingForPrices()
    {
        // Act: ResolveAsync returns null unless a test arranges a listing
        var result = await _sut.History("XNAS", "ZZZZ", Input(), CancellationToken.None);

        // Assert
        StatusCodeOf(result).Should().Be(StatusCodes.Status404NotFound);
        _requests.Should().BeEmpty();
    }

    [Fact]
    public async Task History_WhenProviderHasNoSeries_Returns404()
    {
        // Arrange: the listing verifies, but the provider returns null
        ArrangeListing();

        // Act
        var result = await _sut.History("XNAS", "AAPL", Input(), CancellationToken.None);

        // Assert
        StatusCodeOf(result).Should().Be(StatusCodes.Status404NotFound);
    }

    #endregion

    #region Provider failures

    [Theory]
    [InlineData(MarketDataFailureReason.RateLimited, BusyMessage)]
    [InlineData(MarketDataFailureReason.Unavailable, ProviderDownMessage)]
    [InlineData(MarketDataFailureReason.AccessDenied, ProviderDownMessage)] // visitors can't fix a bad key
    public async Task History_WhenPricesCannotLoad_Returns503ProblemWithThePagesWording(
        MarketDataFailureReason reason, string expectedDetail)
    {
        // Arrange
        ArrangeListing();
        PricesFail(reason);

        // Act
        var result = await _sut.History("XNAS", "AAPL", Input(), CancellationToken.None);

        // Assert: a full sentence, not a keyword, because visitors read it as the chart's error message
        UnwrapProblem(result, StatusCodes.Status503ServiceUnavailable).Detail.Should().Be(expectedDetail);
    }

    [Fact]
    public async Task History_WhenListingCannotBeVerified_Returns503WithoutAskingForPrices()
    {
        // Arrange: the catalogue lookup fails before any prices are requested
        _listingProviderMock
            .Setup(x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(PriceFailure(MarketDataFailureReason.Unavailable));

        // Act
        var result = await _sut.History("XNAS", "AAPL", Input(), CancellationToken.None);

        // Assert
        UnwrapProblem(result, StatusCodes.Status503ServiceUnavailable);
        _requests.Should().BeEmpty();
    }

    [Fact]
    public async Task History_WhenPricesCannotLoad_KeepsTheProviderMessageOutOfTheResponse()
    {
        // Arrange: provider messages can carry URLs or account details; they belong in the log, not in the browser
        ArrangeListing();
        var failure = PricesFail(MarketDataFailureReason.Unavailable);

        // Act
        var result = await _sut.History("XNAS", "AAPL", Input(), CancellationToken.None);

        // Assert
        UnwrapProblem(result, StatusCodes.Status503ServiceUnavailable).Detail.Should().NotContain(failure.Message);
    }

    [Theory]
    [InlineData(MarketDataFailureReason.Unavailable, LogLevel.Warning)]
    [InlineData(MarketDataFailureReason.RateLimited, LogLevel.Warning)]
    [InlineData(MarketDataFailureReason.AccessDenied, LogLevel.Error)] // a key or plan problem needs a person, not a retry
    public async Task History_WhenPricesCannotLoad_LogsByReason(MarketDataFailureReason reason, LogLevel expectedLevel)
    {
        // Arrange
        ArrangeListing();
        var failure = PricesFail(reason);

        // Act
        await _sut.History("XNAS", "AAPL", Input(), CancellationToken.None);

        // Assert
        var entry = _logger.Entries.Should().ContainSingle(e => ReferenceEquals(e.Exception, failure)).Subject;
        entry.Level.Should().Be(expectedLevel);
        entry.Message.Should().StartWith("Get price history");
    }

    #endregion

    #region Helpers

    private static PriceHistoryInput Input(string range = "1M", bool adjusted = true) =>
        new() { Range = range, Adjusted = adjusted };

    /// <summary>Apple on Nasdaq verifies; the provider still has no series.</summary>
    private VerifiedStockListing ArrangeListing()
    {
        var listing = Listing();
        _listingProviderMock
            .Setup(x => x.ResolveAsync(listing.Stock, It.IsAny<CancellationToken>()))
            .ReturnsAsync(listing);
        return listing;
    }

    /// <summary>Apple on Nasdaq verifies and the provider returns <paramref name="series"/>, three winter days by default.</summary>
    private VerifiedStockListing ArrangeApple(HistoricalPriceSeries? series = null)
    {
        var listing = ArrangeListing();
        ProviderReturns(series ?? Series());
        return listing;
    }

    /// <summary>The provider answers with <paramref name="series"/> and records each request in <see cref="_requests"/>.</summary>
    private void ProviderReturns(HistoricalPriceSeries? series) =>
        _historyProviderMock
            .Setup(x => x.GetHistoricalPricesAsync(It.IsAny<HistoricalPriceRequest>(), It.IsAny<CancellationToken>()))
            .Callback<HistoricalPriceRequest, CancellationToken>((request, _) => _requests.Add(request))
            .ReturnsAsync(series);

    private MarketDataUnavailableException PricesFail(MarketDataFailureReason reason)
    {
        var failure = PriceFailure(reason);
        _historyProviderMock
            .Setup(x => x.GetHistoricalPricesAsync(It.IsAny<HistoricalPriceRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);
        return failure;
    }

    private static MarketDataUnavailableException PriceFailure(MarketDataFailureReason reason) =>
        new("Alpaca", reason, $"Alpaca failed: {reason}.");

    // Ok(response) and returning the response itself are both a 200. Convert() is what MVC calls to turn an
    // ActionResult<T> into the result it runs, so either way this sees an ObjectResult.
    private static PriceHistoryResponse UnwrapOk(ActionResult<PriceHistoryResponse> result)
    {
        var objectResult = ((IConvertToActionResult)result).Convert().Should().BeAssignableTo<ObjectResult>().Subject;
        (objectResult.StatusCode ?? StatusCodes.Status200OK).Should().Be(StatusCodes.Status200OK);
        return objectResult.Value.Should().BeOfType<PriceHistoryResponse>().Subject;
    }

    // Problem(...) is an ObjectResult holding ProblemDetails. Outside a request there's no ProblemDetailsFactory,
    // so ControllerBase builds a plain ProblemDetails itself; the 503 and the detail are still there to check.
    private static ProblemDetails UnwrapProblem(ActionResult<PriceHistoryResponse> result, int expectedStatus)
    {
        var objectResult = ((IConvertToActionResult)result).Convert().Should().BeAssignableTo<ObjectResult>().Subject;
        objectResult.StatusCode.Should().Be(expectedStatus);
        return objectResult.Value.Should().BeAssignableTo<ProblemDetails>().Subject;
    }

    // NotFound() is a StatusCodeResult and Problem() an ObjectResult; both report their status through this interface.
    private static int? StatusCodeOf(ActionResult<PriceHistoryResponse> result) =>
        ((IConvertToActionResult)result).Convert().Should().BeAssignableTo<IStatusCodeActionResult>().Subject.StatusCode;

    #endregion
}
