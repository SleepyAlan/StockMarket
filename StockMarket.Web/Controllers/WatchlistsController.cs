using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Features.Watchlists.CreateWatchlist;
using StockMarket.Application.Features.Watchlists.GetWatchlistDetails;
using StockMarket.Application.Features.Watchlists.GetWatchlists;
using StockMarket.Web.Extensions;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Alerts;
using StockMarket.Web.Models.Watchlists;

namespace StockMarket.Web.Controllers;

[Authorize]
[Route("watchlists")]
public sealed class WatchlistsController : Controller
{
    private readonly GetWatchlistsHandler _getWatchlists;
    private readonly CreateWatchlistHandler _createWatchlist;
    private readonly GetWatchlistDetailsHandler _getWatchlistsDetails;

    public WatchlistsController(
        GetWatchlistsHandler getWatchlists,
        CreateWatchlistHandler createWatchlist,
        GetWatchlistDetailsHandler getWatchlistDetails)
    {
        _getWatchlists = getWatchlists;
        _createWatchlist = createWatchlist;
        _getWatchlistsDetails = getWatchlistDetails;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        return await IndexViewAsync(new CreateWatchlistInput(), cancellationToken);
    }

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

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {

        var details = await _getWatchlistsDetails
            .HandleAsync(new GetWatchlistDetailsQuery(id), cancellationToken);

        if (details is null)
        {
            return NotFound();
        }

        var model = WatchlistMapper.ToDetailsViewModel(details);
        return View(nameof(Details), model);
    }

    private async Task<IActionResult> IndexViewAsync(CreateWatchlistInput newWatchlist, CancellationToken cancellationToken)
    {
        var model = WatchlistMapper.ToIndexViewModel(
                await _getWatchlists.HandleAsync(new GetWatchlistsQuery(), cancellationToken),
                newWatchlist);
        return View(nameof(Index), model);
    }
}
