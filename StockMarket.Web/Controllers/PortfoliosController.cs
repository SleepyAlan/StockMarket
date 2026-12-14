using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Features.Portfolios.CreatePortfolio;
using StockMarket.Application.Features.Portfolios.GetPortfolios;
using StockMarket.Web.Extensions;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Alerts;
using StockMarket.Web.Models.Portfolios;

namespace StockMarket.Web.Controllers;

[Authorize]
[Route("portfolios")]
public sealed class PortfoliosController : Controller
{
    private readonly GetPortfoliosHandler _getPortfolios;
    private readonly CreatePortfolioHandler _createPortfolio;

    public PortfoliosController(
        GetPortfoliosHandler getPortfolios,
        CreatePortfolioHandler createPortfolio)
    {
        _getPortfolios = getPortfolios;
        _createPortfolio = createPortfolio;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        return await IndexViewAsync(new CreatePortfolioInput(), cancellationToken);
    }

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

    private async Task<IActionResult> IndexViewAsync(
        CreatePortfolioInput newPortfolio,
        CancellationToken cancellationToken)
    {
        var portfolios = await _getPortfolios.HandleAsync(new GetPortfoliosQuery(), cancellationToken);
        var model = PortfolioMapper.ToIndexViewModel(portfolios, newPortfolio);
        return View(nameof(Index), model);
    }
}
