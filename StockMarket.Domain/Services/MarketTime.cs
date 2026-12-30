namespace StockMarket.Domain.Services;

/// <summary>
/// The market's own clock. US exchanges keep New York time, so "today" and "midnight" mean New York's, whatever the
/// server's time zone. It's in the domain because a transaction can't be dated after today in New York; the pages'
/// dates and the price-history range use it too, so none of them can disagree.
/// </summary>
public static class MarketTime
{
    /// <summary>
    /// America/New_York, looked up once. On Windows, .NET maps the IANA id to "Eastern Standard Time" through ICU;
    /// if this throws, the host has no time-zone data (e.g. a slim Linux image without tzdata).
    /// </summary>
    public static TimeZoneInfo Eastern { get; } = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    /// <summary>
    /// The calendar date in New York at <paramref name="instant"/>: 8:00 PM on Dec 2 there is already Dec 3 in UTC,
    /// but this returns Dec 2. It can be a weekend or a holiday; nothing here knows the trading calendar.
    /// </summary>
    public static DateOnly TradingDate(DateTimeOffset instant) =>
        // ConvertTime keeps the input's offset in play; instant.Date would be the date at the input's own offset.
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Eastern).DateTime);

    /// <summary>
    /// 00:00 in New York on <paramref name="date"/>, carrying that night's offset (-05:00 in winter, -04:00 in summer).
    /// Clocks change at 2:00 AM, so midnight always exists and is never ambiguous.
    /// </summary>
    public static DateTimeOffset StartOfDay(DateOnly date)
    {
        // Kind is Unspecified, a wall-clock time, which GetUtcOffset reads as New York time.
        DateTime midnight = date.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(midnight, Eastern.GetUtcOffset(midnight));
    }
}
