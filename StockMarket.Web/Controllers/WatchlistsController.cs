using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Features.Watchlists.CreateWatchlist;
using StockMarket.Application.Features.Watchlists.GetWatchlists;
using StockMarket.Domain.Entities;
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

    public WatchlistsController(
        GetWatchlistsHandler getWatchlists,
        CreateWatchlistHandler createWatchlist)
    {
        _getWatchlists = getWatchlists;
        _createWatchlist = createWatchlist;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        // Handler checks for user identity
        var result = await _getWatchlists
            .HandleAsync(new GetWatchlistsQuery(), cancellationToken);

        var model = WatchlistMapper
            .ToIndexViewModel(result, new CreateWatchlistInput());

        return View(model);
    }

    [HttpPost("")]
    public async Task<IActionResult> Create(
        CreateWatchlistInput newWatchlist, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(
                "Index",
                WatchlistMapper.ToIndexViewModel(
                    await _getWatchlists.HandleAsync(new GetWatchlistsQuery(), cancellationToken),
                    newWatchlist));
        }

        try
        {
            Guid newWatchListId = await _createWatchlist
                .HandleAsync(new CreateWatchlistCommand(newWatchlist.Name), cancellationToken);
            TempData.AddAlert(AlertLevel.Success, $"Watchlist “{newWatchlist.Name}” created.");
            return RedirectToAction("Index");
        }
        catch (DuplicateWatchlistNameException)
        {
            ModelState.AddModelError(nameof(newWatchlist.Name), "You already have a watchlist with this name.");
        }

        return View("Index",
            WatchlistMapper.ToIndexViewModel(
                await _getWatchlists.HandleAsync(new GetWatchlistsQuery(), cancellationToken),
                newWatchlist));
    }
}
