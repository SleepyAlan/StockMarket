using FluentAssertions;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Stocks;
using static StockMarket.Web.Tests.Builders.PriceHistoryTestData;

namespace StockMarket.Web.Tests.Mapping;

public sealed class PriceHistoryMapperTests
{
    #region Series

    [Fact]
    public void ToResponse_CopiesCurrencyAndProvider()
    {
        // Act
        var response = PriceHistoryMapper.ToResponse(Series(currency: "USD", provider: "Alpaca"));

        // Assert
        response.Currency.Should().Be("USD");
        response.Provider.Should().Be("Alpaca");
    }

    [Theory]
    [InlineData(PriceAdjustmentMode.Raw, false)]
    [InlineData(PriceAdjustmentMode.SplitAdjusted, true)]
    [InlineData(PriceAdjustmentMode.SplitDividendAndSpinOffAdjusted, true)]
    public void ToResponse_IsAdjustedUnlessTheSeriesIsRaw(PriceAdjustmentMode adjustment, bool expected)
    {
        // Act
        var response = PriceHistoryMapper.ToResponse(Series(adjustment: adjustment));

        // Assert
        response.Adjusted.Should().Be(expected);
    }

    [Fact]
    public void ToResponse_WhenSeriesIsNull_Throws()
    {
        // Act
        var act = () => PriceHistoryMapper.ToResponse(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    #endregion

    #region Bars

    [Theory]
    [InlineData("2026-11-30T05:00:00Z", "2026-11-30")] // midnight EST
    [InlineData("2026-07-01T04:00:00Z", "2026-07-01")] // midnight EDT
    public void ToResponse_DatesEachBarByItsNewYorkMidnight(string timestampUtc, string expectedTime)
    {
        // Act
        var response = PriceHistoryMapper.ToResponse(Series(bars: [Bar(timestampUtc)]));

        // Assert
        response.Bars.Should().ContainSingle().Which.Time.Should().Be(expectedTime);
    }

    [Fact]
    public void ToResponse_CopiesPricesAndVolume()
    {
        // Arrange
        var bar = Bar("2026-11-30T05:00:00Z", open: 276.10m, high: 279.50m, low: 275.60m, close: 278.85m, volume: 41_300_000);

        // Act
        var response = PriceHistoryMapper.ToResponse(Series(bars: [bar]));

        // Assert
        response.Bars.Should().ContainSingle().Which.Should().Be(
            new PriceBarResponse("2026-11-30", 276.10m, 279.50m, 275.60m, 278.85m, 41_300_000));
    }

    [Fact]
    public void ToResponse_KeepsTheBarsInOrder()
    {
        // Act: the handler has already sorted them, and Lightweight Charts rejects times that aren't strictly ascending
        var response = PriceHistoryMapper.ToResponse(Series(bars: ThreeDays()));

        // Assert
        response.Bars.Select(bar => bar.Time).Should().Equal("2026-11-25", "2026-11-27", "2026-11-30");
    }

    [Fact]
    public void ToResponse_WithNoBars_ReturnsAnEmptyList()
    {
        // Act: an empty range is a normal answer (a 200 with no bars), not an error
        var response = PriceHistoryMapper.ToResponse(Series(bars: []));

        // Assert
        response.Bars.Should().NotBeNull().And.BeEmpty();
    }

    #endregion
}
