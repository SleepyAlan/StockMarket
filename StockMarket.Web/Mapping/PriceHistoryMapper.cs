using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Web.Models.Stocks;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Mapping;

public static class PriceHistoryMapper
{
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
