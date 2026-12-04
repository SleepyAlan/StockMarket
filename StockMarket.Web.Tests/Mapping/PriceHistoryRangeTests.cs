using FluentAssertions;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Stocks;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;

namespace StockMarket.Web.Tests.Mapping;

public sealed class PriceHistoryRangeTests
{
    // 13:30 UTC on Jul 2, 2026 is 9:30 AM in New York (EDT, UTC-4), the opening bell.
    private static readonly DateTimeOffset SummerOpen = new(2026, 7, 2, 13, 30, 0, TimeSpan.Zero);

    // 01:00 UTC on Dec 3, 2026 is 8:00 PM on Dec 2 in New York (EST, UTC-5).
    private static readonly DateTimeOffset WinterEvening = new(2026, 12, 3, 1, 0, 0, TimeSpan.Zero);

    #region Window

    [Theory]
    [InlineData("1M", "2026-06-02T04:00:00Z")]
    [InlineData("3M", "2026-04-02T04:00:00Z")]
    [InlineData("1Y", "2025-07-02T04:00:00Z")]
    [InlineData("5Y", "2021-07-02T04:00:00Z")]
    public void For_EachRange_StartsAtMidnightInNewYorkThatManyMonthsBack(string range, string expectedFromUtc)
    {
        // Act
        var (fromUtc, _) = PriceHistoryRange.For(range, SummerOpen);

        // Assert
        fromUtc.Should().Be(Utc(expectedFromUtc));
    }

    [Fact]
    public void For_EndsAtNow()
    {
        // Act
        var (_, toUtc) = PriceHistoryRange.For("1M", SummerOpen);

        // Assert
        toUtc.Should().Be(SummerOpen);
    }

    [Fact]
    public void For_ReturnsTheStartInUtc()
    {
        // Act
        var (fromUtc, _) = PriceHistoryRange.For("1M", SummerOpen);

        // Assert: Be() compares instants only, so check the offset too; the name promises UTC
        fromUtc.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void For_InTheEveningInNewYork_CountsBackFromTheNewYorkDate()
    {
        // Act: 8 PM on Dec 2 in New York is already Dec 3 in UTC; counting from the UTC date would start on Nov 3
        var (fromUtc, _) = PriceHistoryRange.For("1M", WinterEvening);

        // Assert
        fromUtc.Should().Be(Utc("2026-11-02T05:00:00Z"));
    }

    [Theory]
    [InlineData("2026-12-03T01:00:00Z", "2026-09-02T04:00:00Z")] // now in EST, start in EDT
    [InlineData("2026-04-10T14:00:00Z", "2026-01-10T05:00:00Z")] // now in EDT, start in EST
    public void For_AcrossADaylightSavingChange_UsesTheStartDatesOwnOffset(string nowUtc, string expectedFromUtc)
    {
        // Act
        var (fromUtc, _) = PriceHistoryRange.For("3M", Utc(nowUtc));

        // Assert
        fromUtc.Should().Be(Utc(expectedFromUtc));
    }

    [Theory]
    [InlineData("2026-03-31T16:00:00Z", "2026-02-28T05:00:00Z")] // there's no Feb 31, so AddMonths clamps to Feb 28
    [InlineData("2028-03-31T16:00:00Z", "2028-02-29T05:00:00Z")] // leap year
    public void For_FromTheEndOfALongMonth_ClampsToTheEndOfTheShorterOne(string nowUtc, string expectedFromUtc)
    {
        // Act
        var (fromUtc, _) = PriceHistoryRange.For("1M", Utc(nowUtc));

        // Assert
        fromUtc.Should().Be(Utc(expectedFromUtc));
    }

    #endregion

    #region Unknown ranges

    [Theory]
    [InlineData("2Y")]
    [InlineData("1m")] // case-sensitive, like [AllowedValues]
    [InlineData("1W")]
    [InlineData("")]
    public void For_UnknownRange_Throws(string range)
    {
        // Act
        var act = () => PriceHistoryRange.For(range, SummerOpen);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void For_AcceptsEveryRangeTheInputAllows()
    {
        // Arrange: read the list off PriceHistoryInput, so a new button value without a mapping fails here, not as a 500
        var attribute = typeof(PriceHistoryInput)
            .GetProperty(nameof(PriceHistoryInput.Range))!
            .GetCustomAttribute<AllowedValuesAttribute>();
        attribute.Should().NotBeNull("PriceHistoryInput.Range is validated with [AllowedValues]");

        // Act and assert
        attribute!.Values.Should().NotBeEmpty();
        foreach (var value in attribute.Values)
        {
            var act = () => PriceHistoryRange.For((string)value!, SummerOpen);
            act.Should().NotThrow($"PriceHistoryInput allows '{value}'");
        }
    }

    #endregion

    #region Helpers

    private static DateTimeOffset Utc(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);

    #endregion
}
