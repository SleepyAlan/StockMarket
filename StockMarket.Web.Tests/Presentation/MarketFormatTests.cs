using FluentAssertions;
using StockMarket.Domain.ValueObjects;
using StockMarket.Web.Presentation;
using System.Globalization;

namespace StockMarket.Web.Tests.Presentation;

public sealed class MarketFormatTests
{
    // U+2212 MINUS SIGN. The hyphen key types U+002D, which looks almost the same but won't match.
    private const string Minus = "\u2212";

    // 18:00 UTC on Nov 28, 2026 is 1:00 PM in New York (EST, UTC-5).
    private static readonly DateTimeOffset WinterAfternoonUtc = new(2026, 11, 28, 18, 0, 0, TimeSpan.Zero);

    #region Price

    [Theory]
    [InlineData("278.85", "$278.85")]
    [InlineData("612.4", "$612.40")]
    [InlineData("1", "$1.00")]
    [InlineData("1234.5", "$1,234.50")]
    public void Price_FromOneDollarUp_ShowsTwoDecimalsWithSeparators(string amount, string expected)
    {
        // Act
        var text = MarketFormat.Price(Usd(amount));

        // Assert
        text.Should().Be(expected);
    }

    [Theory]
    [InlineData("0.4512", "$0.4512")]
    [InlineData("0.0512", "$0.0512")]
    [InlineData("0.5", "$0.50")]
    public void Price_UnderOneDollar_ShowsUpToFourDecimals(string amount, string expected)
    {
        // Act
        var text = MarketFormat.Price(Usd(amount));

        // Assert
        text.Should().Be(expected);
    }

    [Theory]
    [InlineData("278.845", "$278.85")] // banker's rounding would give $278.84
    [InlineData("0.12345", "$0.1235")] // banker's rounding would give $0.1234
    public void Price_AtAMidpoint_RoundsAwayFromZero(string amount, string expected)
    {
        // Act
        var text = MarketFormat.Price(Usd(amount));

        // Assert
        text.Should().Be(expected);
    }

    [Fact]
    public void Price_InAnotherCurrency_HasNoSymbol()
    {
        // Act: the page shows the currency code beside the price, so the number stands alone
        var text = MarketFormat.Price(new Money(12.5m, new CurrencyCode("EUR")));

        // Assert
        text.Should().Be("12.50");
    }

    #endregion

    #region Amount

    [Theory]
    [InlineData("1500", "$1,500.00")]
    [InlineData("1234567.8", "$1,234,567.80")]
    [InlineData("0.01", "$0.01")]
    [InlineData("0.5", "$0.50")]
    [InlineData("0", "$0.00")]
    public void Amount_ShowsCentsAndSeparators(string amount, string expected)
    {
        // Act
        var text = MarketFormat.Amount(Usd(amount));

        // Assert
        text.Should().Be(expected);
    }

    [Theory]
    [InlineData("0.4512", "$0.45")] // Price shows $0.4512
    [InlineData("0.125", "$0.13")] // banker's rounding would give $0.12
    [InlineData("-0.125", Minus + "$0.13")]
    public void Amount_WithMoreThanTwoDecimals_RoundsToTheCentAwayFromZero(string amount, string expected)
    {
        // Act
        var text = MarketFormat.Amount(Usd(amount));

        // Assert
        text.Should().Be(expected);
    }

    [Fact]
    public void Amount_WhenNegative_PutsTheMinusBeforeTheSymbol()
    {
        // Act
        var text = MarketFormat.Amount(Usd("-1500"));

        // Assert
        text.Should().Be($"{Minus}$1,500.00");
    }

    [Fact]
    public void Amount_ThatRoundsToZero_HasNoMinus()
    {
        // Act
        var text = MarketFormat.Amount(Usd("-0.004"));

        // Assert
        text.Should().Be("$0.00");
    }

    [Fact]
    public void Amount_InAnotherCurrency_HasNoSymbol()
    {
        // Act: "$" alone would look like US dollars
        var text = MarketFormat.Amount(new Money(1500m, new CurrencyCode("CAD")));

        // Assert
        text.Should().Be("1,500.00");
    }

    [Fact]
    public void Amount_WhenNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => MarketFormat.Amount(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("amount");
    }

    #endregion

    #region Change

    [Fact]
    public void Change_WhenPriceRose_IsUpWithPlusSigns()
    {
        // Act
        var change = MarketFormat.Change(Usd("278.85"), Usd("275.73"));

        // Assert
        change.Should().Be(new PriceChange("+3.12 (+1.13%)", PriceDirection.Up));
    }

    [Fact]
    public void Change_WhenPriceFell_IsDownWithMinusSigns()
    {
        // Act
        var change = MarketFormat.Change(Usd("612.40"), Usd("614.25"));

        // Assert
        change.Should().Be(new PriceChange($"{Minus}1.85 ({Minus}0.30%)", PriceDirection.Down));
    }

    [Fact]
    public void Change_WhenPriceIsUnchanged_IsFlatWithoutSigns()
    {
        // Act
        var change = MarketFormat.Change(Usd("100"), Usd("100"));

        // Assert
        change.Should().Be(new PriceChange("0.00 (0.00%)", PriceDirection.Flat));
    }

    [Fact]
    public void Change_WhenItRoundsToZero_IsFlatWithAZeroPercent()
    {
        // Act: +0.004 displays as 0.00, so it's Flat, and the raw +0.40% would contradict the 0.00 beside it
        var change = MarketFormat.Change(Usd("1.004"), Usd("1.00"));

        // Assert
        change.Should().Be(new PriceChange("0.00 (0.00%)", PriceDirection.Flat));
    }

    [Fact]
    public void Change_UnderOneDollar_UsesThePricesFourDecimals()
    {
        // Act
        var change = MarketFormat.Change(Usd("0.4512"), Usd("0.4498"));

        // Assert
        change.Should().Be(new PriceChange("+0.0014 (+0.31%)", PriceDirection.Up));
    }

    [Fact]
    public void Change_InThousands_UsesSeparators()
    {
        // Act
        var change = MarketFormat.Change(Usd("120000"), Usd("118765.43"));

        // Assert
        change.Should().Be(new PriceChange("+1,234.57 (+1.04%)", PriceDirection.Up));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void Change_WhenPreviousCloseIsNotPositive_Throws(string previousClose)
    {
        // Act: there's no percentage change from zero
        var act = () => MarketFormat.Change(Usd("10"), Usd(previousClose));

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    #endregion

    #region Times and dates

    [Fact]
    public void EasternTime_InWinter_UsesStandardTime()
    {
        // Act
        var text = MarketFormat.EasternTime(WinterAfternoonUtc);

        // Assert
        text.Should().Be("Nov 28, 1:00 PM ET");
    }

    [Fact]
    public void EasternTime_InSummer_UsesDaylightTime()
    {
        // Act: 13:30 UTC on Jul 2 is 9:30 AM EDT (UTC-4), the opening bell
        var text = MarketFormat.EasternTime(new DateTimeOffset(2026, 7, 2, 13, 30, 0, TimeSpan.Zero));

        // Assert
        text.Should().Be("Jul 2, 9:30 AM ET");
    }

    [Fact]
    public void EasternTime_WithANonUtcOffset_ConvertsTheSameInstant()
    {
        // Act: 11:00 in Edmonton (UTC-7) is 18:00 UTC; reading .DateTime would drop the offset
        var text = MarketFormat.EasternTime(new DateTimeOffset(2026, 11, 28, 11, 0, 0, TimeSpan.FromHours(-7)));

        // Assert
        text.Should().Be("Nov 28, 1:00 PM ET");
    }

    [Fact]
    public void Date_ShowsMonthDayAndYear()
    {
        // Act
        var text = MarketFormat.Date(new DateOnly(1980, 12, 12));

        // Assert
        text.Should().Be("Dec 12, 1980");
    }

    [Fact]
    public void EasternDate_ShowsTheDateInNewYork()
    {
        // Act
        var text = MarketFormat.EasternDate(WinterAfternoonUtc);

        // Assert
        text.Should().Be("Nov 28, 2026");
    }

    [Theory]
    [InlineData("2026-12-06T04:30:00Z", "Dec 5, 2026")] // 11:30 PM EST on Dec 5; the UTC date is already Dec 6
    [InlineData("2026-12-06T05:00:00Z", "Dec 6, 2026")] // midnight EST
    [InlineData("2026-07-04T03:59:00Z", "Jul 3, 2026")] // 11:59 PM EDT on Jul 3
    [InlineData("2026-07-04T04:00:00Z", "Jul 4, 2026")] // midnight EDT
    public void EasternDate_AroundMidnightInNewYork_FollowsNewYork(string instantUtc, string expected)
    {
        // Act
        var text = MarketFormat.EasternDate(DateTimeOffset.Parse(instantUtc, CultureInfo.InvariantCulture));

        // Assert
        text.Should().Be(expected);
    }

    [Fact]
    public void EasternDate_WithANonUtcOffset_UsesTheSameInstant()
    {
        // Act: 10:30 PM on Dec 5 in Edmonton (UTC-7) is 12:30 AM on Dec 6 in New York
        var text = MarketFormat.EasternDate(new DateTimeOffset(2026, 12, 5, 22, 30, 0, TimeSpan.FromHours(-7)));

        // Assert
        text.Should().Be("Dec 6, 2026");
    }

    [Theory]
    [InlineData("2026-11-30T05:00:00Z", "2026-11-30")] // midnight EST, how Alpaca stamps a winter bar
    [InlineData("2026-07-01T04:00:00Z", "2026-07-01")] // midnight EDT, a summer bar
    public void ChartDate_AtMidnightInNewYork_IsThatDate(string instantUtc, string expected)
    {
        // Act
        var text = MarketFormat.ChartDate(DateTimeOffset.Parse(instantUtc, CultureInfo.InvariantCulture));

        // Assert
        text.Should().Be(expected);
    }

    [Fact]
    public void ChartDate_InTheEveningInNewYork_UsesTheNewYorkDate()
    {
        // Act: 01:00 UTC on Dec 3 is 8:00 PM on Dec 2 in New York; the UTC date would put the bar a day late
        var text = MarketFormat.ChartDate(new DateTimeOffset(2026, 12, 3, 1, 0, 0, TimeSpan.Zero));

        // Assert
        text.Should().Be("2026-12-02");
    }

    #endregion

    #region Culture

    [Fact]
    public void Output_IgnoresTheCurrentCulture()
    {
        // Arrange: German writes 1.234,50 and abbreviates months differently
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");

        try
        {
            // Act and assert
            MarketFormat.Price(Usd("1234.5")).Should().Be("$1,234.50");
            MarketFormat.Amount(Usd("1234.5")).Should().Be("$1,234.50");
            MarketFormat.EasternTime(WinterAfternoonUtc).Should().Be("Nov 28, 1:00 PM ET");
            MarketFormat.Date(new DateOnly(1980, 12, 12)).Should().Be("Dec 12, 1980");
            MarketFormat.EasternDate(WinterAfternoonUtc).Should().Be("Nov 28, 2026");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void ChartDate_IgnoresACultureWithAnotherCalendar()
    {
        // Arrange: Thai dates use the Buddhist calendar, where 2026 is 2569
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("th-TH");

        try
        {
            // Act and assert
            MarketFormat.ChartDate(new DateTimeOffset(2026, 12, 2, 17, 0, 0, TimeSpan.Zero)).Should().Be("2026-12-02");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    #endregion

    #region Helpers

    private static Money Usd(string amount) =>
        new(decimal.Parse(amount, CultureInfo.InvariantCulture), new CurrencyCode("USD"));

    #endregion
}
