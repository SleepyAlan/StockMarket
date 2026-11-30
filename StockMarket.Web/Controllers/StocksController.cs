using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Features.Stocks.SearchStocks;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Stocks;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Controllers;

[Route("stocks")]
public sealed class StocksController : Controller
{
    private readonly SearchStocksHandler _searchStocks;
    private readonly ILogger<StocksController> _logger;

    public StocksController(
        SearchStocksHandler searchStocks,
        ILogger<StocksController> logger)
    {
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
            LogUnavailable(ex);

            // Unlike other exceptions, this one is expected to happen occasionally,
            // so we return a custom 503 Service Unavailable response.
            var result = View(StockSearchViewModel.Unavailable(input.Query, ex.Reason));
            result.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return result;
        }
    }

    // GET /stocks/XNAS/AAPL Work in progress. This is a placeholder for the details page, which will be implemented in a future PR.
    [HttpGet("{mic:length(4)}/{symbol}")]
    public IActionResult Details(string mic, string symbol)
    {
        ViewData["Symbol"] = symbol.ToUpperInvariant();
        ViewData["Exchange"] = ExchangeNames.For(mic);
        return View();
    }

    #region Non-action helpers

    private void LogUnavailable(MarketDataUnavailableException ex)
    {
        if (ex.Reason == MarketDataFailureReason.AccessDenied)
        {
            _logger.LogError(ex, "Stock search failed: {Provider} rejected the credentials", ex.Provider);
        }
        else
        {
            _logger.LogWarning(ex, "Stock search unavailable: {Provider} {Reason}", ex.Provider, ex.Reason);
        }
    }

    #endregion
}
