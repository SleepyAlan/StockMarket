using FluentAssertions;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.ValueObjects;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Stocks;

namespace StockMarket.Web.Tests.Mapping;

public sealed class StockSearchMapperTests
{
    [Fact]
    public void ToViewModel_ShowsOnlyVerifiedHitsInHandlerOrderAndCountsTheRest()
    {
        // Arrange
        IReadOnlyList<StockSearchResult> results =
            [Verified("META"), Unverified("META.MX"), Verified("METV", "ARCX", "ETP"), Unverified("FB2A.DE")];

        // Act
        var model = StockSearchMapper.ToViewModel("meta", results);

        // Assert
        model.Status.Should().Be(StockSearchStatus.Results);
        model.Results.Select(r => r.Symbol).Should().Equal("META", "METV");
        model.Results[1].ExchangeName.Should().Be("NYSE Arca");
        model.Results[1].SecurityType.Should().Be("ETP");
        model.UnsupportedCount.Should().Be(2);
        model.UnsupportedNote.Should().Be("2 matches are listed on exchanges this app doesn't cover yet.");
    }

    [Fact]
    public void ToViewModel_WhenNothingIsVerified_ReturnsNoResults()
    {
        // Act
        var model = StockSearchMapper.ToViewModel("apple", [Unverified("AAPL.SW")]);

        // Assert
        model.Status.Should().Be(StockSearchStatus.NoResults);
        model.Results.Should().BeEmpty();
        model.UnsupportedNote.Should().Be("1 match is listed on an exchange this app doesn't cover yet.");
    }

    [Fact]
    public void ToViewModel_WhenEverythingVerifies_HasNoUnsupportedNote()
    {
        // Act
        var model = StockSearchMapper.ToViewModel("aapl", [Verified("AAPL")]);

        // Assert
        model.UnsupportedNote.Should().BeNull();
        model.ResultsHeading.Should().Be("1 match for “aapl”");
    }

    [Fact]
    public void ToViewModel_CapsRowsAndSaysHowManyWereLeftOut()
    {
        // Arrange
        var results = Enumerable.Range(0, StockSearchMapper.MaxResults + 5)
            .Select(i => Verified($"S{i:00}"))
            .ToList();

        // Act
        var model = StockSearchMapper.ToViewModel("s", results);

        // Assert
        model.Results.Should().HaveCount(StockSearchMapper.MaxResults);
        model.TotalCount.Should().Be(StockSearchMapper.MaxResults + 5);
        model.ResultsHeading.Should().Be($"Showing {StockSearchMapper.MaxResults} of {StockSearchMapper.MaxResults + 5} matches for “s”");
    }

    #region Helpers
    private static StockSearchResult Verified(string symbol, string mic = "XNAS", string? type = "Common Stock") =>
        new(new TickerSymbol(symbol), $"{symbol} CORP", new ExchangeCode(mic), new CurrencyCode("USD"), type);

    private static StockSearchResult Unverified(string symbol) =>
        new(new TickerSymbol(symbol), $"{symbol} CORP", Exchange: null, Currency: null);
    #endregion
}
