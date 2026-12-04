using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Features.Stocks.GetHistoricalPrices;
using StockMarket.Web.Extensions;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Stocks;

namespace StockMarket.Web.Controllers.Api;

/// <summary>
/// The JSON endpoint behind the details page's price chart. Failures come back as ProblemDetails (RFC 9457);
/// <c>[ApiController]</c> also gives an empty 404 that body, so the chart's fetch never receives the HTML error page.
/// </summary>
[ApiController]
[Route("api/stocks")]
public sealed class StockHistoryController : ControllerBase
{
    private readonly GetHistoricalPricesHandler _getHistoricalPrices;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<StockHistoryController> _logger;

    public StockHistoryController(
        GetHistoricalPricesHandler getHistoricalPrices,
        TimeProvider timeProvider, 
        ILogger<StockHistoryController> logger)
    {
        _getHistoricalPrices = getHistoricalPrices;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// <c>GET /api/stocks/{mic}/{symbol}/history?range=1M&amp;adjusted=true</c>: daily bars for the chosen range, up to now.
    /// </summary>
    /// <param name="mic">The exchange's MIC, e.g. XNAS, in any case.</param>
    /// <param name="symbol">The ticker, e.g. AAPL or BRK.B, in any case.</param>
    /// <param name="input">Range and adjustment. Invalid values never reach this method; they're a 400.</param>
    /// <param name="cancellationToken">Cancelled when the chart aborts the request, which also stops the provider call.</param>
    /// <returns>
    /// 200 with the bars, possibly none; 404 when the route isn't a listed stock on a supported exchange or the provider
    /// has no data; 503 with a detail written for visitors when the provider can't be reached.
    /// </returns>
    [HttpGet("{mic:length(4)}/{symbol}/history")]
    public async Task<ActionResult<PriceHistoryResponse>> History(
        string mic, 
        string symbol, 
        [FromQuery] PriceHistoryInput input, 
        CancellationToken cancellationToken)
    {
        if (!StockRoute.TryParse(mic, symbol, out var stock))
        {
            return NotFound();
        }
        var (FromUtc, ToUtc) = PriceHistoryRange.For(input.Range, _timeProvider.GetUtcNow());
        var adjustment = input.Adjusted 
            ? PriceAdjustmentMode.SplitDividendAndSpinOffAdjusted
            : PriceAdjustmentMode.Raw;

        var query = new GetHistoricalPricesQuery(
            stock,
            FromUtc,
            ToUtc,
            HistoricalPriceInterval.OneDay,
            adjustment);

        try
        {
            var series = await _getHistoricalPrices.HandleAsync(query, cancellationToken);
            if (series is null) return NotFound();
            return PriceHistoryMapper.ToResponse(series);

        }
        catch (MarketDataUnavailableException ex)
        {
            _logger.LogMarketDataUnavailable(ex, "Get price history");
            var details = ex.Reason switch
            {
                MarketDataFailureReason.RateLimited =>
                    "Stock data is busy right now. Wait a minute and try again.",
                _ => "Stock data is temporarily unavailable because the market-data provider isn't responding. Try again in a minute."
            };
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                detail: details);
        }
}
}
