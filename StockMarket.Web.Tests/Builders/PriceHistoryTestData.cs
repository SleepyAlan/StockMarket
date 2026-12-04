using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.ValueObjects;
using System.Globalization;

namespace StockMarket.Web.Tests.Builders;

/// <summary>
/// Daily bars for the price-history tests. The defaults describe Apple on Nasdaq, adjusted, from Alpaca;
/// pass arguments only for the part a test is about.
/// </summary>
internal static class PriceHistoryTestData
{
    /// <summary>
    /// A daily bar. Alpaca stamps each one at midnight New York time, written in UTC:
    /// "2026-11-30T05:00:00Z" in winter (EST), "2026-07-01T04:00:00Z" in summer (EDT).
    /// </summary>
    public static HistoricalPriceBar Bar(
        string timestampUtc,
        decimal open = 276.10m,
        decimal high = 279.50m,
        decimal low = 275.60m,
        decimal close = 278.85m,
        long volume = 41_300_000) =>
        new(DateTimeOffset.Parse(timestampUtc, CultureInfo.InvariantCulture), open, high, low, close, volume);

    /// <summary>Three trading days in ascending order, as the handler returns them. Nov 26, 2026 is Thanksgiving.</summary>
    public static HistoricalPriceBar[] ThreeDays() =>
    [
        Bar("2026-11-25T05:00:00Z", 271.10m, 273.40m, 270.55m, 272.80m, 38_200_000),
        Bar("2026-11-27T05:00:00Z", 272.90m, 276.00m, 272.15m, 275.73m, 22_900_000),
        Bar("2026-11-30T05:00:00Z", 276.10m, 279.50m, 275.60m, 278.85m, 41_300_000)
    ];

    public static HistoricalPriceSeries Series(
        IReadOnlyList<HistoricalPriceBar>? bars = null,
        PriceAdjustmentMode adjustment = PriceAdjustmentMode.SplitDividendAndSpinOffAdjusted,
        string currency = "USD",
        string provider = "Alpaca",
        string symbol = "AAPL",
        string mic = "XNAS") =>
        new(
            new StockReference(new TickerSymbol(symbol), new ExchangeCode(mic)),
            new CurrencyCode(currency),
            HistoricalPriceInterval.OneDay,
            adjustment,
            provider,
            MarketDataFeed.Sip,
            bars ?? ThreeDays());
}
