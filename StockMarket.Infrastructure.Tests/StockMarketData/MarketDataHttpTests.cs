using Polly.Timeout;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Infrastructure.StockMarketData.Alpaca;
using StockMarket.Infrastructure.StockMarketData.Finnhub;
using StockMarket.Infrastructure.Tests.Helpers;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace StockMarket.Infrastructure.Tests.StockMarketData;

/// <summary>
/// The failure translation both market-data clients share (MarketDataHttp), exercised
/// through FinnhubClient, plus one check that AlpacaClient reports its own provider name.
/// </summary>
public sealed class MarketDataHttpTests
{
    public sealed record Payload(string Name);

    private static FinnhubClient CreateFinnhubClient(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new HttpClient(new StubHttpMessageHandler(respond))
        {
            BaseAddress = new Uri("https://finnhub.io/api/v1/")
        });

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    #region Success

    [Fact]
    public async Task GetAsync_WhenResponseIsValid_ReturnsDeserializedBody()
    {
        // Arrange
        var client = CreateFinnhubClient(_ => Json("""{ "name": "ok" }"""));

        // Act
        var result = await client.GetAsync<Payload>("anything");

        // Assert
        Assert.Equal("ok", result?.Name);
    }

    #endregion

    #region Status codes

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, MarketDataFailureReason.RateLimited)]
    [InlineData(HttpStatusCode.Unauthorized, MarketDataFailureReason.AccessDenied)]
    [InlineData(HttpStatusCode.Forbidden, MarketDataFailureReason.AccessDenied)]
    [InlineData(HttpStatusCode.NotFound, MarketDataFailureReason.Unavailable)]
    [InlineData(HttpStatusCode.InternalServerError, MarketDataFailureReason.Unavailable)]
    [InlineData(HttpStatusCode.BadGateway, MarketDataFailureReason.Unavailable)]
    public async Task GetAsync_WhenStatusIsNotSuccess_ThrowsWithMatchingReason(
        HttpStatusCode statusCode, MarketDataFailureReason expectedReason)
    {
        // Arrange
        var client = CreateFinnhubClient(_ => new HttpResponseMessage(statusCode));

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => client.GetAsync<Payload>("quote?symbol=AAPL"));

        // Assert
        Assert.Equal(FinnhubClient.ProviderName, ex.Provider);
        Assert.Equal(expectedReason, ex.Reason);
    }

    [Fact]
    public async Task GetAsync_WhenRateLimitedWithRetryAfter_ExposesTheDelay()
    {
        // Arrange
        var client = CreateFinnhubClient(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
            return response;
        });

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => client.GetAsync<Payload>("search?q=apple"));

        // Assert
        Assert.Equal(TimeSpan.FromSeconds(30), ex.RetryAfter);
    }

    [Fact]
    public async Task GetAsync_WhenRequestFails_KeepsTheQueryStringOutOfTheMessage()
    {
        // Arrange
        var client = CreateFinnhubClient(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => client.GetAsync<Payload>("search?q=private-term"));

        // Assert
        Assert.Contains("search", ex.Message);
        Assert.DoesNotContain("private-term", ex.Message);
    }

    #endregion

    #region Transport and parsing failures

    [Fact]
    public async Task GetAsync_WhenBodyIsMalformed_ThrowsUnavailableWrappingJsonException()
    {
        // Arrange
        var client = CreateFinnhubClient(_ => Json("""{ "name": """));

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => client.GetAsync<Payload>("anything"));

        // Assert
        Assert.Equal(MarketDataFailureReason.Unavailable, ex.Reason);
        Assert.IsAssignableFrom<JsonException>(ex.InnerException);
    }

    [Fact]
    public async Task GetAsync_WhenNetworkFails_ThrowsUnavailable()
    {
        // Arrange
        var client = CreateFinnhubClient(_ => throw new HttpRequestException("No such host is known."));

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => client.GetAsync<Payload>("anything"));

        // Assert
        Assert.Equal(MarketDataFailureReason.Unavailable, ex.Reason);
        Assert.IsType<HttpRequestException>(ex.InnerException);
    }

    [Fact]
    public async Task GetAsync_WhenResiliencePipelineTimesOut_ThrowsUnavailable()
    {
        // Arrange: what the standard resilience handler throws when its timeout fires
        var client = CreateFinnhubClient(_ => throw new TimeoutRejectedException());

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => client.GetAsync<Payload>("anything"));

        // Assert
        Assert.Equal(MarketDataFailureReason.Unavailable, ex.Reason);
    }

    [Fact]
    public async Task GetAsync_WhenHttpClientTimesOut_ThrowsUnavailable()
    {
        // Arrange: a cancellation the caller didn't ask for is a timeout
        var client = CreateFinnhubClient(_ => throw new TaskCanceledException("The request timed out."));

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => client.GetAsync<Payload>("anything"));

        // Assert
        Assert.Equal(MarketDataFailureReason.Unavailable, ex.Reason);
    }

    [Fact]
    public async Task GetAsync_WhenCallerCancels_PropagatesCancellationUnwrapped()
    {
        // Arrange
        var client = CreateFinnhubClient(_ => Json("""{ "name": "ok" }"""));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act & Assert: an OperationCanceledException, not a provider failure
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetAsync<Payload>("anything", cts.Token));
    }

    #endregion

    #region Provider name

    [Fact]
    public async Task AlpacaClient_WhenRequestFails_ReportsAlpacaAsTheProvider()
    {
        // Arrange
        var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)))
        {
            BaseAddress = new Uri("https://data.alpaca.markets/v2/")
        };
        var client = new AlpacaClient(httpClient);

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => client.GetAsync<Payload>("stocks/AAPL/bars"));

        // Assert
        Assert.Equal(AlpacaClient.ProviderName, ex.Provider);
    }

    #endregion
}
