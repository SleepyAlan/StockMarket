using FluentAssertions;
using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.StockMarketData.Finnhub;
using StockMarket.Infrastructure.StockMarketData.Finnhub.Providers;
using StockMarket.Infrastructure.Tests.Helpers;

namespace StockMarket.Infrastructure.Tests.StockMarketData.Finnhub;

public sealed class FinnhubQuoteProviderTests
{
    private static readonly VerifiedStockListing Aapl = new(
        new StockReference(new TickerSymbol("AAPL"), new ExchangeCode("XNAS")),
        new CurrencyCode("USD"), "AAPL", "Finnhub");

    private Uri? _requested;

    #region Test helpers

    private FinnhubQuoteProvider CreateSut(string json)
    {
        var handler = new StubHttpMessageHandler(request =>
        {
            _requested = request.RequestUri;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://finnhub.io/api/v1/") };
        return new FinnhubQuoteProvider(new FinnhubClient(httpClient), NullLogger<FinnhubQuoteProvider>.Instance);
    }

    #endregion

    #region GetStockQuoteAsync Tests

    [Fact]
    public async Task UsesTheListingsCurrency()
    {
        // Arrange: a CAD listing proves the currency comes from the listing, not the database or a default
        var listing = Aapl with { Currency = new CurrencyCode("CAD") };
        var sut = CreateSut("""{ "c": 278.85, "pc": 275.73, "t": 1796083200 }""");

        // Act
        var quote = await sut.GetStockQuoteAsync(listing);

        // Assert
        quote.Should().NotBeNull();
        quote!.Price.Should().Be(new Money(278.85m, new CurrencyCode("CAD")));
        quote.PreviousClose.Should().Be(new Money(275.73m, new CurrencyCode("CAD")));
        quote.AtThisTimeUtc.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1796083200));
        quote.Stock.Should().Be(listing.Stock);
        quote.Provider.Should().Be(FinnhubClient.ProviderName);
        _requested!.PathAndQuery.Should().Be("/api/v1/quote?symbol=AAPL");
    }

    [Fact]
    public async Task WhenFinnhubAnswersWithZeros_ReturnsNull()
    {
        // Arrange: Finnhub's answer for a symbol it doesn't know
        var sut = CreateSut("""{ "c": 0, "d": null, "dp": null, "h": 0, "l": 0, "o": 0, "pc": 0, "t": 0 }""");

        // Act
        var quote = await sut.GetStockQuoteAsync(Aapl);

        // Assert
        quote.Should().BeNull();
    }

    [Fact]
    public async Task WhenThereIsNoPreviousClose_LeavesItNull()
    {
        // Arrange
        var sut = CreateSut("""{ "c": 10.5, "pc": 0, "t": 1796083200 }""");

        // Act
        var quote = await sut.GetStockQuoteAsync(Aapl);

        // Assert
        quote!.PreviousClose.Should().BeNull();
    }

    #endregion
}