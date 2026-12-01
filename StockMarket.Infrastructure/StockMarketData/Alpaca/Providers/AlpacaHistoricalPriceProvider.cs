using Microsoft.Extensions.Logging;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Infrastructure.StockMarketData.Alpaca.DTOs;

namespace StockMarket.Infrastructure.StockMarketData.Alpaca.Providers;

public sealed class AlpacaHistoricalPriceProvider : IHistoricalPriceProvider
{
    /// <summary>
    /// The free plan serves SIP bars once they're 15 minutes old. The extra minute
    /// covers clock drift between this server and Alpaca's.
    /// </summary>
    public static readonly TimeSpan SipDelay = TimeSpan.FromMinutes(16);

    /// <summary>Alpaca's maximum page size. Five years of daily bars fit in one request.</summary>
    public const int PageSize = 10_000;

    /// <summary>
    /// A guard against paging for minutes, not a limit the chart reaches: only minute bars over a long
    /// range need more than one page.
    /// </summary>
    public const int MaxPages = 5;

    private readonly AlpacaClient _client;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AlpacaHistoricalPriceProvider> _logger;

    public AlpacaHistoricalPriceProvider(
        AlpacaClient client,
        TimeProvider timeProvider,
        ILogger<AlpacaHistoricalPriceProvider> logger)
    {
        _client = client;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<HistoricalPriceSeries?> GetHistoricalPricesAsync(
        HistoricalPriceRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // "Up to now" is the normal request and the newest 15 minutes just aren't available yet,
        // so the end is trimmed instead of the request failing.
        var latestAvailable = _timeProvider.GetUtcNow() - SipDelay;
        var toUtc = request.ToUtc < latestAvailable ? request.ToUtc : latestAvailable;

        var bars = new List<HistoricalPriceBar>();

        if (request.FromUtc < toUtc)
        {
            string? pageToken = null;
            int pages = 0;

            do
            {
                if (++pages > MaxPages)
                {
                    _logger.LogWarning(
                        "Stopped after {MaxPages} pages of Alpaca bars for {Stock}; returning the first {Count}.",
                        MaxPages, request.Listing.Stock, bars.Count);
                    break;
                }

                var response = await _client.GetAsync<AlpacaHistoricalBarsResponse>(
                    BuildPath(request, toUtc, pageToken), cancellationToken);

                if (response is null) return null;

                foreach (var bar in response.Bars ?? [])
                {
                    // Alpaca's start and end are both inclusive; the request is [FromUtc, ToUtc).
                    if (bar.Timestamp < request.FromUtc || bar.Timestamp >= toUtc)
                    {
                        continue;
                    }

                    bars.Add(new HistoricalPriceBar(
                        TimestampUtc: bar.Timestamp.ToUniversalTime(),
                        Open: bar.Open,
                        High: bar.High,
                        Low: bar.Low,
                        Close: bar.Close,
                        Volume: bar.Volume));
                }

                pageToken = response.NextPageToken;
            }
            while (!string.IsNullOrEmpty(pageToken));
        }

        return new HistoricalPriceSeries(
            Stock: request.Listing.Stock,
            Currency: request.Listing.Currency,
            Interval: request.Interval,
            Adjustment: request.Adjustment,
            Provider: AlpacaClient.ProviderName,
            Feed: MarketDataFeed.Sip,
            Bars: bars);
    }

    #region Private Helpers

    // https://docs.alpaca.markets/reference/stockbars
    private static string BuildPath(HistoricalPriceRequest request, DateTimeOffset toUtc, string? pageToken)
    {
        string path =
            $"stocks/{Uri.EscapeDataString(request.Listing.Stock.Symbol.Value)}/bars" +
            $"?timeframe={RetrieveTimeframe(request)}" +
            $"&start={Uri.EscapeDataString(request.FromUtc.ToString("O"))}" +
            $"&end={Uri.EscapeDataString(toUtc.ToString("O"))}" +
            $"&adjustment={RetrieveAdjustment(request)}" +
            "&feed=sip" +
            $"&limit={PageSize}" +
            "&sort=asc";

        return string.IsNullOrEmpty(pageToken)
            ? path
            : $"{path}&page_token={Uri.EscapeDataString(pageToken)}";
    }

    private static string RetrieveAdjustment(HistoricalPriceRequest request) =>
        request.Adjustment switch
        {
            PriceAdjustmentMode.Raw => "raw",
            PriceAdjustmentMode.SplitAdjusted => "split",
            PriceAdjustmentMode.DividendAdjusted => "dividend",
            PriceAdjustmentMode.SpinOffAdjusted => "spin-off",
            PriceAdjustmentMode.SplitDividendAndSpinOffAdjusted => "all",
            _ => throw new NotSupportedException("Unsupported price adjustment mode.")
        };

    private static string RetrieveTimeframe(HistoricalPriceRequest request) =>
        request.Interval switch
        {
            HistoricalPriceInterval.OneMinute => "1Min",
            HistoricalPriceInterval.FiveMinutes => "5Min",
            HistoricalPriceInterval.FifteenMinutes => "15Min",
            HistoricalPriceInterval.OneHour => "1Hour",
            HistoricalPriceInterval.OneDay => "1Day",
            HistoricalPriceInterval.OneWeek => "1Week",
            HistoricalPriceInterval.OneMonth => "1Month",
            HistoricalPriceInterval.ThreeMonths => "3Month",
            HistoricalPriceInterval.SixMonths => "6Month",
            HistoricalPriceInterval.OneYear => "12Month",
            _ => throw new NotSupportedException("Unsupported historical price interval.")
        };

    #endregion
}
