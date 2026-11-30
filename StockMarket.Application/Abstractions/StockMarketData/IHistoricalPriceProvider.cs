using StockMarket.Application.Common.Models.MarketData;

namespace StockMarket.Application.Abstractions.StockMarketData;

public interface IHistoricalPriceProvider
{
    Task<HistoricalPriceSeries?> GetHistoricalPricesAsync(
        HistoricalPriceRequest request,
        CancellationToken cancellationToken = default);
}
