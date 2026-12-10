using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Application.Features.Stocks.GetStockDetails;
using StockMarket.Application.Features.Stocks.SearchStocks;
using StockMarket.Application.Features.Watchlists.GetWatchlistMemberships;
using StockMarket.Web.Extensions;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Stocks;

namespace StockMarket.Web.Controllers;

/// <summary>
/// Stock search and each listing's page. Both read market data through the Application handlers; the page also reads
/// the signed-in user's watchlists for its Add menu.
/// </summary>
/// <remarks>
/// Open to everyone. Adding to a watchlist posts to <see cref="WatchlistsController"/>, which requires signing in.
/// </remarks>
[Route("stocks")]
public sealed class StocksController : Controller
{
    private readonly SearchStocksHandler _searchStocks;
    private readonly GetStockDetailsHandler _getStockDetails;
    private readonly GetWatchlistMembershipsHandler _getWatchlistMemberships;
    private readonly ILogger<StocksController> _logger;

    public StocksController(
        SearchStocksHandler searchStocks,
        GetStockDetailsHandler getStockDetails,
        GetWatchlistMembershipsHandler getWatchlistMemberships,
        ILogger<StocksController> logger)
    {
        _getStockDetails = getStockDetails;
        _searchStocks = searchStocks;
        _getWatchlistMemberships = getWatchlistMemberships;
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
            _logger.LogMarketDataUnavailable(ex, "Stock search");

            // Unlike other exceptions, this one is expected to happen occasionally,
            // so we return a custom 503 Service Unavailable response.
            var result = View(StockSearchViewModel.Unavailable(input.Query, ex.Reason));
            result.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return result;
        }
    }

    /// <summary>
    /// GET /stocks/{mic}/{symbol}: a listing's page, with its quote, price chart and company facts, and for a signed-in
    /// user, their watchlists in the header's Add menu.
    /// </summary>
    /// <remarks>
    /// The route values are parsed first, so a malformed MIC or symbol is a 404, not a 500. Watchlists are read only
    /// after the listing is found, never for the 404 and 503 pages. A failed quote or profile is logged, and the rest
    /// of the page still renders, the menu included. While the catalogue can't be reached, a stock someone has added
    /// still gets its page from the stored listing, and the catalogue's failure is logged as "Verify listing".
    /// </remarks>
    /// <returns>
    /// The Details view; the ListingError view with a 404 when there's no such listing; or the ListingError view with a
    /// 503 when the catalogue can't be reached and nobody has added the stock, so there's nothing to show.
    /// </returns>
    [HttpGet("{mic:length(4)}/{symbol}")]
    public async Task<IActionResult> Details(string mic, string symbol, CancellationToken cancellationToken)
    {
        StockDetailsResult? result = null;
        if (StockRoute.TryParse(mic, symbol, out var stock))
        {
            try
            {   // Returns null when exchange isn't supported or symbol isn't found on that exchange.
                result = await _getStockDetails
                    .HandleAsync(new GetStockDetailsQuery(stock), cancellationToken);
            }
            catch (MarketDataUnavailableException ex)
            {
                _logger.LogMarketDataUnavailable(ex, "Get stock details");
                return ListingErrorView(
                    ListingErrorViewModel.Unavailable(mic, symbol, ex.Reason),
                    StatusCodes.Status503ServiceUnavailable);
            }
        }

        if (result is null)
        {
            return ListingErrorView(
                ListingErrorViewModel.NotFound(mic, symbol),
                StatusCodes.Status404NotFound);
        }

        if (result.Profile.Status == MarketDataStatus.Failed && result.Profile.Error is not null)
        {
            _logger.LogMarketDataUnavailable(result.Profile.Error, "Get company profile");
        }

        if (result.Quote.Status == MarketDataStatus.Failed && result.Quote.Error is not null)
        {
            _logger.LogMarketDataUnavailable(result.Quote.Error, "Get quote");
        }

        if (result.CatalogueError is not null)
        {
            _logger.LogMarketDataUnavailable(result.CatalogueError, "Verify listing");
        }

        IReadOnlyList<WatchlistMembership>? watchlists = null;

        if (User?.Identity?.IsAuthenticated == true)
        {
            watchlists = await _getWatchlistMemberships.HandleAsync(
                new GetWatchlistMembershipsQuery(result.Listing.Stock), cancellationToken);
        }

        return View(StockDetailsMapper.ToViewModel(result, watchlists));
    }

    #region Non-action helpers

    private IActionResult ListingErrorView(ListingErrorViewModel model, int statusCode)
    {
        var viewResult = View("ListingError", model);
        viewResult.StatusCode = statusCode;
        return viewResult;
    }

    #endregion
}
