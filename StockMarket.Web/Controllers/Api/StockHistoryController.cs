using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Features.Stocks.GetHistoricalPrices;
using StockMarket.Web.Extensions;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Stocks;

namespace StockMarket.Web.Controllers.Api;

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
            var details = ex.Reason == MarketDataFailureReason.RateLimited ? "busy" : "temporarily unavailable";
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                detail: details);
        }
}
}
