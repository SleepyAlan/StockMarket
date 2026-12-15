using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Features.Portfolios.CreatePortfolio;
using StockMarket.Application.Features.Portfolios.GetPortfolioDetails;
using StockMarket.Application.Features.Portfolios.GetPortfolios;
using StockMarket.Web.Extensions;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Alerts;
using StockMarket.Web.Models.Portfolios;

namespace StockMarket.Web.Controllers;

/// <summary>
/// The signed-in user's portfolios: the list with its create form, and each portfolio's own page. Ownership is
/// checked by the Application handlers, never here.
/// </summary>
/// <remarks>
/// <c>[Authorize]</c> is on the class, so no action can be left open by mistake; a signed-out visitor is sent to
/// /account/login with a return URL. The global antiforgery filter covers the POST.
/// </remarks>
[Authorize]
[Route("portfolios")]
public sealed class PortfoliosController : Controller
{
    private readonly GetPortfoliosHandler _getPortfolios;
    private readonly CreatePortfolioHandler _createPortfolio;
    private readonly GetPortfolioDetailsHandler _getPortfolioDetails;

    public PortfoliosController(
        GetPortfoliosHandler getPortfolios,
        CreatePortfolioHandler createPortfolio,
        GetPortfolioDetailsHandler getPortfolioDetails)
    {
        _getPortfolios = getPortfolios;
        _createPortfolio = createPortfolio;
        _getPortfolioDetails = getPortfolioDetails;
    }

    /// <summary>GET /portfolios: the user's portfolios, A to Z, and an empty create form.</summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        return await IndexViewAsync(new CreatePortfolioInput(), cancellationToken);
    }

    /// <summary>
    /// POST /portfolios: creates a portfolio from the form, then redirects to the list with a success alert
    /// (post/redirect/get, so refreshing doesn't post again).
    /// </summary>
    /// <remarks>
    /// Invalid input and a name the user already has both show the list again, with what was typed and the error
    /// under the field.
    /// </remarks>
    /// <returns>A redirect to the list when the portfolio is created; otherwise the Index view.</returns>
    [HttpPost("")]
    public async Task<IActionResult> Create(CreatePortfolioInput newPortfolio, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var command = new CreatePortfolioCommand(newPortfolio.Name);
                await _createPortfolio.HandleAsync(command, cancellationToken);
                TempData.AddAlert(AlertLevel.Success, $"Portfolio “{newPortfolio.Name}” created.");
                return RedirectToAction(nameof(Index));
            }
            catch (DuplicatePortfolioNameException)
            {
                ModelState.AddModelError(
                    nameof(CreatePortfolioInput.Name), "You already have a portfolio with this name.");
            }
        }

        // Invalid model or duplicate portfolio name, redisplay the form with validation error.
        return await IndexViewAsync(newPortfolio, cancellationToken);
    }

    /// <summary>GET /portfolios/{id}: one of the user's portfolios.</summary>
    /// <remarks>
    /// An unknown id and someone else's portfolio both get a 404, so guessing ids reveals nothing. A malformed id never
    /// reaches this action: the guid route constraint turns it away first.
    /// </remarks>
    /// <returns>The Details view, or an empty 404 that the status-code page renders as "Page not found".</returns>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            var query = new GetPortfolioDetailsQuery(id);
            var details = await _getPortfolioDetails
                .HandleAsync(query, cancellationToken);

            if (details is not null)
            {
                var model = PortfolioMapper.ToDetailsViewModel(details);
                return View(model);
            }
        }
        return NotFound();
    }

    /// <summary>
    /// The Index view with the user's portfolios and <paramref name="newPortfolio"/> in the form: a fresh input on
    /// a visit, the posted one after a failed create. The view is named because a failed POST would otherwise look
    /// for Create.cshtml.
    /// </summary>
    private async Task<IActionResult> IndexViewAsync(
        CreatePortfolioInput newPortfolio,
        CancellationToken cancellationToken)
    {
        var portfolios = await _getPortfolios.HandleAsync(new GetPortfoliosQuery(), cancellationToken);
        var model = PortfolioMapper.ToIndexViewModel(portfolios, newPortfolio);
        return View(nameof(Index), model);
    }
}
