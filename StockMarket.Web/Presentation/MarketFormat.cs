using StockMarket.Domain.Services;
using StockMarket.Domain.ValueObjects;
using System.Globalization;

namespace StockMarket.Web.Presentation;

/// <summary>
/// Display rules for market numbers and times, shared by every page that shows prices so the details page,
/// watchlists and holdings can't drift apart. Output never depends on the server's culture.
/// </summary>
public static class MarketFormat
{
    // U+2212 MINUS SIGN: as wide as "+", so signed numbers line up.
    private const string Minus = "\u2212";

    /// <summary>"$278.85", "$1,234.50", "$0.4512". Only USD gets a symbol; the page shows the currency code beside it.</summary>
    public static string Price(Money price)
    {
        ArgumentNullException.ThrowIfNull(price);

        string text = Round(price.Amount, DecimalsFor(price.Amount))
            .ToString(NumberPattern(price.Amount), CultureInfo.InvariantCulture);

        return Symbol(price.Currency) + text;
    }

    /// <summary>
    /// "$1,500.00": an amount of money, such as a deposit, always to the cent; a negative one is "−$50.00". Market
    /// prices use <see cref="Price"/>, which shows up to four decimals under $1.
    /// </summary>
    public static string Amount(Money amount)
    {
        ArgumentNullException.ThrowIfNull(amount);

        decimal cents = Round(amount.Amount, 2);
        string text = Symbol(amount.Currency) + Math.Abs(cents).ToString("#,##0.00", CultureInfo.InvariantCulture);

        return cents < 0m ? Minus + text : text;
    }

    /// <summary>
    /// "+3.12 (+1.13%)" or "−1.85 (−0.30%)". The change uses the price's decimal rule; the percent always has 2.
    /// A change too small to show is "0.00 (0.00%)" and <see cref="PriceDirection.Flat"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="previousClose"/> is zero or negative.</exception>
    /// <exception cref="ArgumentException">The two amounts are in different currencies.</exception>
    public static PriceChange Change(Money price, Money previousClose)
    {
        ArgumentNullException.ThrowIfNull(price);
        ArgumentNullException.ThrowIfNull(previousClose);

        if (previousClose.Amount <= 0m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(previousClose), previousClose.Amount, "A percentage change needs a positive previous close.");
        }

        if (price.Currency != previousClose.Currency)
        {
            throw new ArgumentException("The price and previous close must be in the same currency.", nameof(previousClose));
        }

        // Round both to the precision the price is shown at, so the change agrees with the number on screen
        // and a difference too small to see comes out as exactly zero.
        int decimals = DecimalsFor(price.Amount);
        decimal change = Round(price.Amount, decimals) - Round(previousClose.Amount, decimals);

        // A fraction (0.0113) rounded to 4 places; the "%" in the format multiplies by 100 and shows 2 (1.13%).
        decimal fraction = Round(change / previousClose.Amount, 4);

        PriceDirection direction = change switch
        {
            > 0m => PriceDirection.Up,
            < 0m => PriceDirection.Down,
            _ => PriceDirection.Flat
        };

        string changeText = change.ToString(Signed(NumberPattern(price.Amount)), CultureInfo.InvariantCulture);
        string percentText = fraction.ToString(Signed("0.00%"), CultureInfo.InvariantCulture);

        return new PriceChange($"{changeText} ({percentText})", direction);
    }

    /// <summary>"Nov 28, 1:00 PM ET": the instant in New York time, correct on both sides of daylight saving.</summary>
    public static string EasternTime(DateTimeOffset instant)
    {
        // ConvertTime keeps the input's offset in play; reading instant.DateTime would drop it.
        DateTimeOffset eastern = TimeZoneInfo.ConvertTime(instant, MarketTime.Eastern);
        return eastern.ToString("MMM d, h:mm tt 'ET'", CultureInfo.InvariantCulture);
    }

    /// <summary>"Dec 12, 1980".</summary>
    public static string Date(DateOnly date) =>
        date.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// "Dec 5, 2026": the calendar date in New York at <paramref name="instant"/>, as <see cref="Date"/> writes it, for
    /// things users do, such as adding a stock to a watchlist. 11:30 PM on Dec 5 in New York is already Dec 6 in UTC;
    /// this still says Dec 5.
    /// </summary>
    public static string EasternDate(DateTimeOffset instant) => Date(MarketTime.TradingDate(instant));

    /// <summary>
    /// "2026-11-28": the calendar date in New York, zero-padded yyyy-MM-dd, which Lightweight Charts reads as a day.
    /// Late evening in New York is already the next day in UTC; the bar still belongs to the New York date.
    /// </summary>
    public static string ChartDate(DateTimeOffset instant) =>
        MarketTime.TradingDate(instant).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    #region Helpers

    // Only USD gets a symbol: "$" alone would be ambiguous for other dollars, and the page shows the code.
    private static string Symbol(CurrencyCode currency) => currency.Value == "USD" ? "$" : string.Empty;

    // $1 and up: cents. Under $1: up to 4 decimals, the tick size sub-dollar stocks trade in.
    private static int DecimalsFor(decimal price) => price < 1m ? 4 : 2;

    // At least 2 decimals; under $1, up to 4 without trailing zeros ("0.50", "0.4512").
    private static string NumberPattern(decimal price) => price < 1m ? "#,##0.00##" : "#,##0.00";

    // Sections are positive;negative;zero. The negative section formats the absolute value, so it supplies
    // its own sign, and a value that rounds to zero lands in the unsigned zero section.
    private static string Signed(string pattern) => $"+{pattern};{Minus}{pattern};{pattern}";

    // Half away from zero, as people expect on a price ($278.845 → $278.85). Math.Round defaults to banker's rounding.
    private static decimal Round(decimal value, int decimals) =>
        Math.Round(value, decimals, MidpointRounding.AwayFromZero);

    #endregion
}

/// <summary>A formatted change and its direction, so a view can pick the colour and arrow without parsing text.</summary>
public sealed record PriceChange(string Text, PriceDirection Direction);

public enum PriceDirection { Flat, Up, Down }
