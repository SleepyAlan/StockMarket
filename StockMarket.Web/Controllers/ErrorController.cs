using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockMarket.Web.Models.Errors;
using System.Diagnostics;

namespace StockMarket.Web.Controllers;

/// <summary>
/// Renders the friendly error page. Reached by re-execution rather than links:
/// UseExceptionHandler("/error") for unhandled exceptions and
/// UseStatusCodePagesWithReExecute("/error/{0}") for empty-bodied 4xx/5xx responses.
/// </summary>
/// <remarks>
/// No [HttpGet]: re-execution keeps the original method, so a failed POST arrives here as a POST.
/// [IgnoreAntiforgeryToken] for the same reason: a POST that failed antiforgery would fail again
/// here, and the visitor would get a blank 400 instead of this page.
/// </remarks>
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ErrorController : Controller
{

    [Route("error")]
    public IActionResult Unhandled()
    {
        return ErrorView(StatusCodes.Status500InternalServerError);
    }

    [Route("error/{statusCode:int}")]
    public IActionResult Status(int statusCode)
    {
        // Typing /error/200 by hand gets a 404 page, not a page claiming 200 is an error.
        return ErrorView(statusCode is >= 400 and <= 599 ? statusCode : StatusCodes.Status404NotFound);
    }


    private ViewResult ErrorView(int statusCode)
    {
        var requestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;

        var result = View("Error", ErrorViewModel.For(statusCode, requestId));
        result.StatusCode = statusCode; // keep the real status on the re-executed response
        return result;
    }
}
