using FluentAssertions;
using StockMarket.Domain.Services;

namespace StockMarket.Domain.Tests.ServiceTests;

public sealed class MarketTimeTests
{
    #region Eastern

    [Fact]
    public void Eastern_IsFiveHoursBehindUtcInWinterAndFourInSummer()
    {
        // Act
        var winter = MarketTime.Eastern.GetUtcOffset(new DateTimeOffset(2026, 12, 2, 17, 0, 0, TimeSpan.Zero));
        var summer = MarketTime.Eastern.GetUtcOffset(new DateTimeOffset(2026, 7, 2, 16, 0, 0, TimeSpan.Zero));

        // Assert
        winter.Should().Be(TimeSpan.FromHours(-5));
        summer.Should().Be(TimeSpan.FromHours(-4));
    }

    #endregion

    #region TradingDate

    [Fact]
    public void TradingDate_InTheEveningInNewYork_IsStillThatDay()
    {
        // Act: 01:00 UTC on Dec 3 is 8:00 PM on Dec 2 in New York (EST, UTC-5)
        var date = MarketTime.TradingDate(new DateTimeOffset(2026, 12, 3, 1, 0, 0, TimeSpan.Zero));

        // Assert
        date.Should().Be(new DateOnly(2026, 12, 2));
    }

    [Fact]
    public void TradingDate_AtMidnightInNewYork_IsTheNewDay()
    {
        // Act: 05:00 UTC on Dec 3 is exactly midnight in New York
        var date = MarketTime.TradingDate(new DateTimeOffset(2026, 12, 3, 5, 0, 0, TimeSpan.Zero));

        // Assert
        date.Should().Be(new DateOnly(2026, 12, 3));
    }

    [Fact]
    public void TradingDate_InSummer_UsesDaylightTime()
    {
        // Act: 04:30 UTC on Jul 3 is 12:30 AM in New York (EDT, UTC-4); a fixed UTC-5 would still say Jul 2
        var date = MarketTime.TradingDate(new DateTimeOffset(2026, 7, 3, 4, 30, 0, TimeSpan.Zero));

        // Assert
        date.Should().Be(new DateOnly(2026, 7, 3));
    }

    [Fact]
    public void TradingDate_WithANonUtcOffset_UsesTheNewYorkDateNotTheInputsDate()
    {
        // Act: 11:00 PM on Dec 2 in Edmonton (UTC-7) is already 1:00 AM on Dec 3 in New York
        var date = MarketTime.TradingDate(new DateTimeOffset(2026, 12, 2, 23, 0, 0, TimeSpan.FromHours(-7)));

        // Assert
        date.Should().Be(new DateOnly(2026, 12, 3));
    }

    #endregion

    #region StartOfDay

    [Theory]
    [InlineData(2026, 12, 2, -5)] // EST
    [InlineData(2026, 7, 2, -4)]  // EDT
    [InlineData(2026, 3, 8, -5)]  // clocks go forward at 2:00 AM that day, so midnight is still EST
    [InlineData(2026, 11, 1, -4)] // clocks go back at 2:00 AM that day, so midnight is still EDT
    public void StartOfDay_IsMidnightInNewYorkWithThatNightsOffset(int year, int month, int day, int offsetHours)
    {
        // Act
        var start = MarketTime.StartOfDay(new DateOnly(year, month, day));

        // Assert: BeExactly checks the offset as well as the instant
        start.Should().BeExactly(new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.FromHours(offsetHours)));
    }

    #endregion
}
