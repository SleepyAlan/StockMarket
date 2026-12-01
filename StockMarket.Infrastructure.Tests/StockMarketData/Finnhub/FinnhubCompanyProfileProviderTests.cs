using FluentAssertions;
using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using StockMarket.Application.Common.Models;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.StockMarketData.Finnhub;
using StockMarket.Infrastructure.StockMarketData.Finnhub.Providers;
using StockMarket.Infrastructure.Tests.Helpers;

namespace StockMarket.Infrastructure.Tests.StockMarketData.Finnhub;

public sealed class FinnhubCompanyProfileProviderTests
{
    private static readonly StockReference Aapl = new(new TickerSymbol("AAPL"), new ExchangeCode("XNAS"));

    #region Test helpers

    private static FinnhubCompanyProfileProvider CreateSut(string json)
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://finnhub.io/api/v1/") };
        return new FinnhubCompanyProfileProvider(
            new FinnhubClient(httpClient), NullLogger<FinnhubCompanyProfileProvider>.Instance);
    }

    private static string Profile(string weburl = "https://www.apple.com/", string logo = "https://static2.finnhub.io/AAPL.png", string ipo = "1980-12-12") =>
        $$"""
        {
          "country": "US", "currency": "USD", "exchange": "NASDAQ NMS - GLOBAL MARKET",
          "finnhubIndustry": "Technology", "ipo": "{{ipo}}", "logo": "{{logo}}",
          "name": "Apple Inc", "ticker": "AAPL", "weburl": "{{weburl}}"
        }
        """;

    #endregion

    #region GetCompanyProfileAsync Tests
    [Fact]
    public async Task MapsTheProfileIncludingLogoAndIpoDate()
    {
        // Act
        var profile = await CreateSut(Profile()).GetCompanyProfileAsync(Aapl);

        // Assert
        profile.Should().NotBeNull();
        profile!.Name.Should().Be("Apple Inc");
        profile.CountryCode.Should().Be("US");
        profile.Industry.Should().Be("Technology");
        profile.WebsiteUrl.Should().Be("https://www.apple.com/");
        profile.LogoUrl.Should().Be("https://static2.finnhub.io/AAPL.png");
        profile.IpoDate.Should().Be(new DateOnly(1980, 12, 12));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com/")]
    [InlineData("www.apple.com")]
    [InlineData("")]
    public async Task DropsWebsitesThatAreNotHttpUrls(string weburl)
    {
        var profile = await CreateSut(Profile(weburl: weburl)).GetCompanyProfileAsync(Aapl);

        profile!.WebsiteUrl.Should().BeNull();
    }

    [Fact]
    public async Task KeepsPlainHttpWebsites()
    {
        var profile = await CreateSut(Profile(weburl: "http://example.com/")).GetCompanyProfileAsync(Aapl);

        profile!.WebsiteUrl.Should().Be("http://example.com/");
    }

    [Fact]
    public async Task DropsLogosThatAreNotHttps()
    {
        var profile = await CreateSut(Profile(logo: "http://static2.finnhub.io/AAPL.png")).GetCompanyProfileAsync(Aapl);

        profile!.LogoUrl.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("12/12/1980")]
    public async Task LeavesAnUnreadableIpoDateNull(string ipo)
    {
        var profile = await CreateSut(Profile(ipo: ipo)).GetCompanyProfileAsync(Aapl);

        profile!.IpoDate.Should().BeNull();
    }

    [Fact]
    public async Task WhenFinnhubHasNoProfile_ReturnsNull()
    {
        // Finnhub's answer for most ETFs on the free plan
        var profile = await CreateSut("{}").GetCompanyProfileAsync(Aapl);

        profile.Should().BeNull();
    }

    #endregion
}