using Microsoft.Extensions.Logging.Abstractions;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Infrastructure.StockMarketData.Finnhub;
using StockMarket.Infrastructure.StockMarketData.Finnhub.Providers;
using StockMarket.Infrastructure.Tests.Helpers;
using System.Net;
using System.Text;
using System.Text.Json;

namespace StockMarket.Infrastructure.Tests.StockMarketData.Finnhub;

public sealed class FinnhubStockSearchProviderTests
{
    #region Valid Path

    [Fact]
    public async Task SearchAsync_WhenResponseIsValid_ReturnsMappedStocks()
    {
        // Arrange
        const string json = """
        {
            "count": 1,
            "result": [
                {
                    "symbol": "MSFT",
                    "displaySymbol": "MSFT",
                    "description": "Microsoft Corporation",
                    "type": "Common Stock"
                }
            ]
        }
        """;

        var handler = new StubHttpMessageHandler(request =>
        {
            Assert.Equal(
                "/api/v1/search",
                request.RequestUri!.AbsolutePath);

            Assert.Contains(
                "q=Microsoft",
                request.RequestUri.Query);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    json,
                    Encoding.UTF8,
                    "application/json")
            };
        });

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://finnhub.io/api/v1/")
        };

        var client = new FinnhubClient(httpClient);

        var sut = new FinnhubStockSearchProvider(client, NullLogger<FinnhubStockSearchProvider>.Instance);

        // Act
        var results = await sut.SearchStocksAsync("Microsoft");

        // Assert
        var stock = Assert.Single(results);

        Assert.Equal("MSFT", stock.Symbol.Value);
        Assert.Equal("Microsoft Corporation", stock.CompanyName);
        Assert.Equal("Common Stock", stock.SecurityType);

        // Search alone doesn't verify exchange/currency; SearchStocksHandler does, against the symbol catalogue.
        Assert.Null(stock.Exchange);
        Assert.Null(stock.Currency);
    }

    #endregion

    #region Empty & Missing Results

    [Fact]
    public async Task SearchAsync_WhenResultIsEmpty_ReturnsEmptyCollection()
    {
        // Arrange
        const string json = """
        {
            "count": 0,
            "result": []
        }
        """;

        var handler = new StubHttpMessageHandler(request =>
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://finnhub.io/api/v1/")
        };

        var client = new FinnhubClient(httpClient);
        var sut = new FinnhubStockSearchProvider(client, NullLogger<FinnhubStockSearchProvider>.Instance);

        // Act
        var results = await sut.SearchStocksAsync("NonExistent");

        // Assert
        Assert.Empty(results);
    }

    [Theory]
    [InlineData(null, "Apple Inc.")]
    [InlineData("", "Apple Inc.")]
    [InlineData("   ", "Apple Inc.")]
    [InlineData("AAPL", null)]
    [InlineData("AAPL", "")]
    [InlineData("AAPL", "   ")]
    public async Task SearchAsync_WhenResultHasInvalidField_SkipsThatEntry(
        string? symbol, string? description)
    {
        // Arrange
        var jsonTemplate = $$"""
        {
            "count": 2,
            "result": [
                {
                    "symbol": {{(symbol == null ? "null" : $"\"{symbol}\"")}},
                    "displaySymbol": "AAPL",
                    "description": {{(description == null ? "null" : $"\"{description}\"")}},
                    "type": "Common Stock"
                },
                {
                    "symbol": "MSFT",
                    "displaySymbol": "MSFT",
                    "description": "Microsoft Corporation",
                    "type": "Common Stock"
                }
            ]
        }
        """;

        var handler = new StubHttpMessageHandler(request =>
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(jsonTemplate, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://finnhub.io/api/v1/")
        };

        var client = new FinnhubClient(httpClient);
        var sut = new FinnhubStockSearchProvider(client, NullLogger<FinnhubStockSearchProvider>.Instance);

        // Act
        var results = await sut.SearchStocksAsync("Test");

        // Assert
        var stock = Assert.Single(results);
        Assert.Equal("MSFT", stock.Symbol.Value);
        Assert.Equal("Microsoft Corporation", stock.CompanyName);
    }

    [Fact]
    public async Task SearchAsync_WhenSomeResultsAreInvalid_ReturnsOnlyValidEntries()
    {
        // Arrange
        const string json = """
        {
            "count": 4,
            "result": [
                {
                    "symbol": "MSFT",
                    "displaySymbol": "MSFT",
                    "description": "Microsoft Corporation",
                    "type": "Common Stock"
                },
                {
                    "symbol": null,
                    "displaySymbol": "GOOG",
                    "description": "Alphabet Inc.",
                    "type": "Common Stock"
                },
                {
                    "symbol": "AAPL",
                    "displaySymbol": "AAPL",
                    "description": null,
                    "type": "Common Stock"
                },
                {
                    "symbol": "AMZN",
                    "displaySymbol": "AMZN",
                    "description": "Amazon.com Inc.",
                    "type": "Common Stock"
                }
            ]
        }
        """;

        var handler = new StubHttpMessageHandler(request =>
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://finnhub.io/api/v1/")
        };

        var client = new FinnhubClient(httpClient);
        var sut = new FinnhubStockSearchProvider(client, NullLogger<FinnhubStockSearchProvider>.Instance);

        // Act
        var results = await sut.SearchStocksAsync("Tech");

        // Assert
        Assert.Equal(2, results.Count);
        Assert.Equal("MSFT", results[0].Symbol.Value);
        Assert.Equal("AMZN", results[1].Symbol.Value);
    }

    #endregion

    #region Unsupported Ticker Format

    [Theory]
    [InlineData("MSFT!")]
    [InlineData("@STOCK")]
    [InlineData("MS#FT")]
    [InlineData("TICK&ER")]
    [InlineData("")]
    [InlineData("12345678901234567890X")]
    [InlineData("/MSFT")]
    [InlineData("-MSFT")]
    public async Task SearchAsync_WhenSymbolFormatIsInvalid_SkipsEntryAndLogsWarning(
        string invalidSymbol)
    {
        // Arrange
        var jsonTemplate = $$"""
        {
            "count": 2,
            "result": [
                {
                    "symbol": "{{invalidSymbol}}",
                    "displaySymbol": "INVALID",
                    "description": "Invalid Symbol Corp",
                    "type": "Common Stock"
                },
                {
                    "symbol": "MSFT",
                    "displaySymbol": "MSFT",
                    "description": "Microsoft Corporation",
                    "type": "Common Stock"
                }
            ]
        }
        """;

        var handler = new StubHttpMessageHandler(request =>
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(jsonTemplate, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://finnhub.io/api/v1/")
        };

        var client = new FinnhubClient(httpClient);
        var sut = new FinnhubStockSearchProvider(client, NullLogger<FinnhubStockSearchProvider>.Instance);

        // Act
        var results = await sut.SearchStocksAsync("Search");

        // Assert
        var stock = Assert.Single(results);
        Assert.Equal("MSFT", stock.Symbol.Value);
        Assert.Equal("Microsoft Corporation", stock.CompanyName);
    }

    #endregion

    #region HTTP Error Responses

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, MarketDataFailureReason.RateLimited)]
    [InlineData(HttpStatusCode.Unauthorized, MarketDataFailureReason.AccessDenied)]
    [InlineData(HttpStatusCode.InternalServerError, MarketDataFailureReason.Unavailable)]
    public async Task SearchAsync_WhenResponseStatusIsError_ThrowsMarketDataUnavailableException(
            HttpStatusCode statusCode, MarketDataFailureReason expectedReason)
    {
        // Arrange
        var handler = new StubHttpMessageHandler(request =>
        {
            return new HttpResponseMessage(statusCode);
        });

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://finnhub.io/api/v1/")
        };

        var client = new FinnhubClient(httpClient);
        var sut = new FinnhubStockSearchProvider(client, NullLogger<FinnhubStockSearchProvider>.Instance);

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => sut.SearchStocksAsync("Microsoft"));

        // Assert
        Assert.Equal(FinnhubClient.ProviderName, ex.Provider);
        Assert.Equal(expectedReason, ex.Reason);
    }

    #endregion

    #region Malformed Response

    [Fact]
    public async Task SearchAsync_WhenJsonIsMalformed_ThrowsException()
    {
        // Arrange
        const string malformedJson = """
        {
            "count": 1,
            "result": [
                {
                    "symbol": "MSFT",
                    "displaySymbol": "MSFT",
                    "description": "Microsoft Corporation"
        """;  // Missing closing braces and array bracket

        var handler = new StubHttpMessageHandler(request =>
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(malformedJson, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://finnhub.io/api/v1/")
        };

        var client = new FinnhubClient(httpClient);
        var sut = new FinnhubStockSearchProvider(client, NullLogger<FinnhubStockSearchProvider>.Instance);

        // Act
        var ex = await Assert.ThrowsAsync<MarketDataUnavailableException>(
            () => sut.SearchStocksAsync("Microsoft"));

        // Assert
        Assert.Equal(MarketDataFailureReason.Unavailable, ex.Reason);
        Assert.IsAssignableFrom<JsonException>(ex.InnerException);
    }

    #endregion
}
