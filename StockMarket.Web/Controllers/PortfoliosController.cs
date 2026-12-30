using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models.Portfolios;
using StockMarket.Application.Features.Portfolios.CreatePortfolio;
using StockMarket.Application.Features.Portfolios.GetPortfolioDetails;
using StockMarket.Application.Features.Portfolios.GetPortfolios;
using StockMarket.Application.Features.Portfolios.RecordDeposit;
using StockMarket.Domain.Exceptions;
using StockMarket.Domain.Services;
using StockMarket.Domain.ValueObjects;
using StockMarket.Web.Extensions;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Alerts;
using StockMarket.Web.Models.Portfolios;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Controllers;

/// <summary>
/// The signed-in user's portfolios: the list with its create form, each portfolio's own page, and its deposit form.
/// Ownership is checked by the Application handlers, never here.
/// </summary>
/// <remarks>
/// <c>[Authorize]</c> is on the class, so no action can be left open by mistake; a signed-out visitor is sent to
/// /account/login with a return URL. The global antiforgery filter covers the POSTs.
/// </remarks>
[Authorize]
[Route("portfolios")]
public sealed class PortfoliosController : Controller
{
    private readonly GetPortfoliosHandler _getPortfolios;
    private readonly CreatePortfolioHandler _createPortfolio;
    private readonly GetPortfolioDetailsHandler _getPortfolioDetails;
    private readonly RecordDepositHandler _recordDeposit;
    private readonly TimeProvider _timeProvider;

    public PortfoliosController(
        GetPortfoliosHandler getPortfolios,
        CreatePortfolioHandler createPortfolio,
        GetPortfolioDetailsHandler getPortfolioDetails,
        RecordDepositHandler recordDeposit,
        TimeProvider timeProvider)
    {
        _getPortfolios = getPortfolios;
        _createPortfolio = createPortfolio;
        _getPortfolioDetails = getPortfolioDetails;
        _recordDeposit = recordDeposit;
        _timeProvider = timeProvider;
    }

    /// <summary>GET /portfolios: the user's portfolios, A to Z, and an empty create form.</summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        return await IndexViewAsync(new CreatePortfolioInput(), cancellationToken);
    }

    /// <summary>
    /// POST /portfolios: creates a portfolio from the form, then redirects to its page with a success alert
    /// (post/redirect/get, so refreshing doesn't post again).
    /// </summary>
    /// <remarks>
    /// Invalid input and a name the user already has both show the list again, with what was typed and the error
    /// under the field.
    /// </remarks>
    /// <returns>A redirect to the new portfolio's page when it's created; otherwise the Index view.</returns>
    [HttpPost("")]
    public async Task<IActionResult> Create(CreatePortfolioInput newPortfolio, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var command = new CreatePortfolioCommand(newPortfolio.Name);
                Guid portfolioId = await _createPortfolio.HandleAsync(command, cancellationToken);
                TempData.AddAlert(AlertLevel.Success, $"Portfolio “{newPortfolio.Name}” created.");
                return RedirectToAction(nameof(Details), new { id = portfolioId });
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
        var query = new GetPortfolioDetailsQuery(id);
        var details = await _getPortfolioDetails
            .HandleAsync(query, cancellationToken);

        if (details is not null)
        {
            var model = PortfolioMapper.ToDetailsViewModel(details);
            return View(model);
        }

        return NotFound();
    }

    /// <summary>
    /// GET /portfolios/{id}/deposit: the deposit form for one of the user's portfolios, with a blank amount and today
    /// in New York as the date.
    /// </summary>
    /// <remarks>
    /// The form and its POST share this URL, so logging in again after a session expires comes back to the form.
    /// </remarks>
    /// <returns>The Deposit view, or an empty 404 when the user has no portfolio with this id.</returns>
    [HttpGet("{id:guid}/deposit")]
    public async Task<IActionResult> Deposit(Guid id, CancellationToken cancellationToken)
    {
        var today = MarketTime.TradingDate(_timeProvider.GetUtcNow());
        var deposit = new RecordDepositInput() { Date = today };
        return await GetDepositView(id, deposit, today, cancellationToken);
    }

    /// <summary>
    /// POST /portfolios/{id}/deposit: records the deposit, then redirects to the portfolio's page with a success alert
    /// (post/redirect/get, so refreshing doesn't record it twice).
    /// </summary>
    /// <remarks>
    /// Invalid input shows the form again as typed, without calling the handler. A date the domain refuses shows the
    /// form again with the allowed range under the date. Anything else propagates; nothing is logged here.
    /// </remarks>
    /// <returns>
    /// A redirect when the deposit is recorded; the Deposit view when something has to be corrected; an empty 404 when
    /// the user has no portfolio with this id.
    /// </returns>
    [HttpPost("{id:guid}/deposit")]
    public async Task<IActionResult> Deposit(
        Guid id,
        RecordDepositInput deposit,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            var today = MarketTime.TradingDate(_timeProvider.GetUtcNow());
            return await GetDepositView(id, deposit, today, cancellationToken);
        }

        // If the model is valid, the properties are non-null, so we can safely get their values.
        DateOnly date = deposit.Date!.Value;
        decimal amount = deposit.Amount!.Value;

        Money? money = null;
        try
        {
            var command = new RecordDepositCommand(id, amount, date);
            money = await _recordDeposit.HandleAsync(command, cancellationToken);
        }
        catch (PortfolioNotFoundException)
        {
            return NotFound();
        }
        catch (TransactionDateOutOfRangeException ex)
        {
            ModelState.AddModelError("Deposit.Date",
                $"Enter a date from {MarketFormat.Date(ex.Earliest)} to {MarketFormat.Date(ex.Latest)} (today in New York).");
            
            return await GetDepositView(id, deposit, ex.Latest, cancellationToken);
        }
        
        TempData.AddAlert(AlertLevel.Success, $"Deposit of {MarketFormat.Amount(money)} recorded for {MarketFormat.Date(date)}.");

        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// The Deposit view for portfolio <paramref name="id"/> with <paramref name="deposit"/> in the form: a fresh input
    /// on a visit, the posted one after a failed POST. An empty 404 when the user has no portfolio with this id.
    /// </summary>
    private async Task<IActionResult> GetDepositView(
        Guid id, RecordDepositInput deposit, DateOnly today, CancellationToken cancellationToken)
    {
        var query = new GetPortfolioDetailsQuery(id);
        PortfolioDetails? details = await _getPortfolioDetails.HandleAsync(query, cancellationToken);

        if (details is null)
        {
            return NotFound();
        }

        var model = PortfolioMapper.ToDepositViewModel(details, deposit, today);
        return View(model);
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
