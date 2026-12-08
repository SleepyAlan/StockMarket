using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Features.Watchlists.AddStockToWatchlist;
using StockMarket.Application.Features.Watchlists.CreateWatchlist;
using StockMarket.Application.Features.Watchlists.GetWatchlistDetails;
using StockMarket.Application.Features.Watchlists.GetWatchlists;
using StockMarket.Application.Features.Watchlists.RemoveStockFromWatchlist;
using StockMarket.Domain.Entities;
using StockMarket.Domain.Exceptions;
using StockMarket.Web.Extensions;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Alerts;
using StockMarket.Web.Models.Watchlists;

namespace StockMarket.Web.Controllers;

/// <summary>
/// The signed-in user's watchlists: the list with its create form, each watchlist's own page, where its stocks can be
/// removed, and adding a stock to one of them. Ownership is checked by the Application handlers, never here.
/// </summary>
/// <remarks>
/// <c>[Authorize]</c> is on the class, so no action can be left open by mistake; a signed-out visitor is sent to
/// /account/login with a return URL. The global antiforgery filter covers the POSTs.
/// </remarks>
[Authorize]
[Route("watchlists")]
public sealed class WatchlistsController : Controller
{
    private readonly GetWatchlistsHandler _getWatchlists;
    private readonly CreateWatchlistHandler _createWatchlist;
    private readonly GetWatchlistDetailsHandler _getWatchlistDetails;
    private readonly RemoveStockFromWatchlistHandler _removeStockFromWatchlist;
    private readonly AddStockToWatchlistHandler _addStockToWatchlist;
    private readonly ILogger<WatchlistsController> _logger;

    public WatchlistsController(
        GetWatchlistsHandler getWatchlists,
        CreateWatchlistHandler createWatchlist,
        GetWatchlistDetailsHandler getWatchlistDetails,
        RemoveStockFromWatchlistHandler removeStockFromWatchlist,
        AddStockToWatchlistHandler addStockToWatchlist,
        ILogger<WatchlistsController> logger)
    {
        _getWatchlists = getWatchlists;
        _createWatchlist = createWatchlist;
        _getWatchlistDetails = getWatchlistDetails;
        _removeStockFromWatchlist = removeStockFromWatchlist;
        _addStockToWatchlist = addStockToWatchlist;
        _logger = logger;
    }

    /// <summary>GET /watchlists: the user's watchlists, A to Z, and an empty create form.</summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        return await IndexViewAsync(new CreateWatchlistInput(), cancellationToken);
    }

    /// <summary>
    /// POST /watchlists: creates a watchlist from the form, then redirects to the list with a success alert
    /// (post/redirect/get, so refreshing doesn't post again).
    /// </summary>
    /// <remarks>
    /// The form posts a single field, Name. Nothing in it starts with this parameter's name, so model binding binds the
    /// input's properties by their own names, and errors are keyed "Name". Invalid input and a taken name both show the
    /// list again, with what was typed and the error under the field.
    /// </remarks>
    /// <returns>
    /// A redirect to the list when the watchlist is created; otherwise the Index view with the error.
    /// </returns>
    [HttpPost("")]
    public async Task<IActionResult> Create(
        CreateWatchlistInput newWatchlist, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await _createWatchlist
                    .HandleAsync(new CreateWatchlistCommand(newWatchlist.Name), cancellationToken);
                TempData.AddAlert(AlertLevel.Success, $"Watchlist “{newWatchlist.Name}” created.");
                return RedirectToAction(nameof(Index));
            }
            catch (DuplicateWatchlistNameException)
            {
                ModelState.AddModelError(nameof(newWatchlist.Name),
                    "You already have a watchlist with this name.");
            }
        }

        return await IndexViewAsync(newWatchlist, cancellationToken);
    }

    /// <summary>
    /// POST /watchlists/{id}/stocks: adds the stock named by the form's MIC and symbol to the watchlist, registering
    /// its listing if it's new, then redirects to the stock's page with an alert.
    /// </summary>
    /// <remarks>
    /// The MIC and symbol choose what's added, so they're parsed here and verified by the handler.
    /// <paramref name="watchlistName"/> only names the watchlist in the alert, so it's trusted for nothing else; a
    /// blank or over-long one gives "your watchlist". A stock that's already there counts as added, and when a
    /// provider can't be reached to register a new one, the alert is a warning instead.
    /// </remarks>
    /// <returns>
    /// A redirect to the stock's page; a 400 when the MIC or symbol can't be parsed; or an empty 404 when the watchlist
    /// isn't the user's or the stock has no listing.
    /// </returns>
    [HttpPost("{id:guid}/stocks")]
    public async Task<IActionResult> AddStock(
        Guid id,
        [FromForm] string? mic,
        [FromForm] string? symbol,
        [FromForm] string? watchlistName,
        CancellationToken cancellationToken)
    {
        if (!StockRoute.TryParse(mic, symbol, out StockReference? stock))
        {
            return BadRequest();
        }

        try
        {
            await _addStockToWatchlist
                .HandleAsync(new AddStockToWatchlistCommand(id, stock), cancellationToken);
        }
        catch (Exception ex) when (ex is WatchlistNotFoundException or StockListingNotFoundException)
        {
            return NotFound();
        }
        catch (MarketDataUnavailableException ex)
        {
            TempData.AddAlert(AlertLevel.Warning,
                $"{stock.Symbol} wasn't added because stock data isn't available right now. Try again in a minute.");
            _logger.LogMarketDataUnavailable(ex, "Add stock to watchlist");
            return RedirectToStockPage(stock);
        }
        catch (StockAlreadyInWatchlistException)
        {
            // Already there: same outcome as adding it.
        }

        var alertText = string.IsNullOrWhiteSpace(watchlistName)
            || watchlistName.Length > Watchlist.NameMaxLength
            ? $"{stock.Symbol} added to your watchlist."
            : $"{stock.Symbol} added to “{watchlistName}”.";

        TempData.AddAlert(AlertLevel.Success, alertText);

        return RedirectToStockPage(stock);
    }

    /// <summary>
    /// POST /watchlists/{id}/stocks/{stockListingId}/remove: removes a stock from the watchlist, then redirects back to
    /// it with a success alert.
    /// </summary>
    /// <remarks>
    /// The stock is removed by the listing id in the URL. <paramref name="symbol"/> comes from the row's hidden field
    /// and only names the stock in the alert, so it's trusted for nothing else; Razor encodes it when it's shown.
    /// </remarks>
    /// <returns>A redirect to the watchlist, or an empty 404 when it doesn't exist or isn't the user's.</returns>
    [HttpPost("{id:guid}/stocks/{stockListingId:guid}/remove")]
    public async Task<IActionResult> RemoveStock(
        Guid id,
        Guid stockListingId,
        [FromForm] string? symbol,
        CancellationToken cancellationToken)
    {
        try
        {
            await _removeStockFromWatchlist
                .HandleAsync(new RemoveStockFromWatchlistCommand(id, stockListingId), cancellationToken);
        }
        catch (WatchlistNotFoundException)
        {
            return NotFound();
        }
        catch (StockNotInWatchlistException)
        {
            // Already gone (a double-click or a stale tab): same outcome as removing it.
        }

        // Removed, or already gone
        const int MaxSymbolLength = 20; // TickerSymbols longest acceptable length.
        var symbolText = string.IsNullOrWhiteSpace(symbol) || symbol.Length > MaxSymbolLength ? "Stock" : symbol;
        TempData.AddAlert(AlertLevel.Success, $"{symbolText} removed from this watchlist.");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>GET /watchlists/{id}: one of the user's watchlists, with its stocks.</summary>
    /// <remarks>
    /// An unknown id and someone else's watchlist both get a 404, so guessing ids reveals nothing; a malformed id never
    /// reaches this action, because of the guid route constraint. The page reads only the database, so it still works
    /// while the market-data provider is down.
    /// </remarks>
    /// <returns>The Details view, or an empty 404 that the status-code page renders as "Page not found".</returns>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var details = await _getWatchlistDetails
            .HandleAsync(new GetWatchlistDetailsQuery(id), cancellationToken);

        if (details is null)
        {
            return NotFound();
        }

        var model = WatchlistMapper.ToDetailsViewModel(details);
        return View(nameof(Details), model);
    }

    /// <summary>
    /// The Index view with the user's watchlists and <paramref name="newWatchlist"/> in the form: a fresh input on a
    /// visit, the posted one after a failed create. The view is named because a failed POST would otherwise look for
    /// Create.cshtml.
    /// </summary>
    private async Task<IActionResult> IndexViewAsync(CreateWatchlistInput newWatchlist, CancellationToken cancellationToken)
    {
        var model = WatchlistMapper.ToIndexViewModel(
                await _getWatchlists.HandleAsync(new GetWatchlistsQuery(), cancellationToken),
                newWatchlist);
        return View(nameof(Index), model);
    }

    /// <summary>A redirect to the stock's page, /stocks/{mic}/{symbol}, with the parsed uppercase values.</summary>
    private IActionResult RedirectToStockPage(StockReference stock)
    {
        return RedirectToAction(
            nameof(StocksController.Details), "Stocks",
            new { mic = stock.Exchange.Value, symbol = stock.Symbol.Value });
    }
}
