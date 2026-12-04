using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Web.Models.Stocks;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Mapping;

/// <summary>
/// Maps an Application <see cref="HistoricalPriceSeries"/> to the API's <see cref="PriceHistoryResponse"/>, as
/// <see cref="StockDetailsMapper"/> does for the details page.
/// </summary>
public static class PriceHistoryMapper
{
    /// <summary>
    /// Copies the currency and provider, marks the series adjusted unless it's <see cref="PriceAdjustmentMode.Raw"/>,
    /// and dates each bar by its New York trading day. Bars keep the handler's ascending order; nothing is re-sorted.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="series"/> is <see langword="null"/>.</exception>
    public static PriceHistoryResponse ToResponse(HistoricalPriceSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);

        bool adjusted = series.Adjustment != PriceAdjustmentMode.Raw;

        return new PriceHistoryResponse(
            series.Currency.Value,
            adjusted,
            series.Provider,
            series.Bars
                .Select(bar => new PriceBarResponse(
                    MarketFormat.ChartDate(bar.TimestampUtc),
                    bar.Open,
                    bar.High,
                    bar.Low,
                    bar.Close,
                    bar.Volume))
                .ToList());
    }
}
