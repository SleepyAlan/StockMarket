using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Features.Stocks.GetStockDetails;
using StockMarket.Application.Features.Stocks.SearchStocks;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Stocks;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Controllers;

[Route("stocks")]
public sealed class StocksController : Controller
{
    private readonly SearchStocksHandler _searchStocks;
    private readonly GetStockDetailsHandler _getStockDetails;
    private readonly ILogger<StocksController> _logger;

    public StocksController(
        SearchStocksHandler searchStocks,
        GetStockDetailsHandler getStockDetails, 
        ILogger<StocksController> logger)
    {
        _getStockDetails = getStockDetails;
        _searchStocks = searchStocks;
        _logger = logger;
    }

    // GET /stocks?q=
    [HttpGet("")]
    public async Task<IActionResult> Index([FromQuery] StockSearchInput input, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.Query))
        {
            return View(StockSearchViewModel.Landing());
        }

        if (!ModelState.IsValid)
        {
            string error = ModelState.Values
                .SelectMany(entry => entry.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault()
                ?? "Check the search and try again.";

            return View(StockSearchViewModel.Invalid(input.Query, error));
        }

        string query = input.Query.Trim();

        try
        {
            var results = await _searchStocks.HandleAsync(new SearchStocksQuery(query), cancellationToken);
            return View(StockSearchMapper.ToViewModel(query, results));
        }
        catch (MarketDataUnavailableException ex)
        {
            LogUnavailable(ex, "Stock search");

            // Unlike other exceptions, this one is expected to happen occasionally,
            // so we return a custom 503 Service Unavailable response.
            var result = View(StockSearchViewModel.Unavailable(input.Query, ex.Reason));
            result.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return result;
        }
    }

    [HttpGet("{mic:length(4)}/{symbol}")]
    public async Task<IActionResult> Details(string mic, string symbol, CancellationToken cancellationToken)
    {
        StockDetailsResult? result = null;
        if (StockRoute.TryParse(mic, symbol, out var stock))
        {
            try
            {
                result = await _getStockDetails
                    .HandleAsync(new GetStockDetailsQuery(stock), cancellationToken);
            }
            catch (MarketDataUnavailableException ex)
            {
                LogUnavailable(ex, "Get stock details");
                var viewResult = View("ListingError", ListingErrorViewModel.Unavailable(mic, symbol, ex.Reason));
                viewResult.StatusCode = StatusCodes.Status503ServiceUnavailable;
                return viewResult;
            }
            
        }
        if (result is null)
        {
            var viewResult = View("ListingError", ListingErrorViewModel.NotFound(mic, symbol));
            viewResult.StatusCode = StatusCodes.Status404NotFound;
            return viewResult;
        }

        if (result.Profile.Status == MarketDataStatus.Failed && result.Profile.Error is not null)
        {
            LogUnavailable(result.Profile.Error, "Get stock details");
        }

        if (result.Quote.Status == MarketDataStatus.Failed && result.Quote.Error is not null)
        {
            LogUnavailable(result.Quote.Error, "Get stock details");
        }

        return View(StockDetailsMapper.ToViewModel(result));
    }

    #region Non-action helpers

    private void LogUnavailable(MarketDataUnavailableException ex, string whatOperationFailed)
    {
        if (ex.Reason == MarketDataFailureReason.AccessDenied)
        {
            _logger.LogError(ex,
                "{Operation} failed: {Provider} rejected the credentials",
                whatOperationFailed, ex.Provider);
        }
        else
        {
            _logger.LogWarning(ex,
                "{Operation} unavailable: {Provider} {Reason}",
                whatOperationFailed, ex.Provider, ex.Reason);
        }
    }

    #endregion
}
