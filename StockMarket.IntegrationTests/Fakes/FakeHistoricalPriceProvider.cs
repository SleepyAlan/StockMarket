using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;

namespace StockMarket.IntegrationTests.Fakes;

/// <summary>
/// In-memory daily bars: a listing has prices only if the test set a series for it. Every request is recorded, so a
/// test can check what the API asked for, and the answer echoes the requested interval and adjustment, as Alpaca's does.
/// The date window isn't applied; a test that cares about it checks <see cref="Requests"/>.
/// </summary>
public sealed class FakeHistoricalPriceProvider : IHistoricalPriceProvider
{
    private readonly Dictionary<StockReference, HistoricalPriceSeries> _series = [];
    private readonly List<HistoricalPriceRequest> _requests = [];

    /// <summary>When set, every request throws it, as if the provider were down.</summary>
    public Exception? Failure { get; set; }

    /// <summary>What the app asked for, oldest first.</summary>
    public IReadOnlyList<HistoricalPriceRequest> Requests => _requests;

    public void Set(HistoricalPriceSeries series) => _series[series.Stock] = series;

    public void Clear()
    {
        _series.Clear();
        _requests.Clear();
        Failure = null;
    }

    public Task<HistoricalPriceSeries?> GetHistoricalPricesAsync(
        HistoricalPriceRequest request, CancellationToken cancellationToken = default)
    {
        _requests.Add(request);

        if (Failure is not null)
        {
            return Task.FromException<HistoricalPriceSeries?>(Failure);
        }

        return Task.FromResult<HistoricalPriceSeries?>(
            _series.TryGetValue(request.Listing.Stock, out var series)
                ? series with { Interval = request.Interval, Adjustment = request.Adjustment }
                : null);
    }
}
