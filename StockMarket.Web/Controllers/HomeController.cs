using Microsoft.AspNetCore.Mvc;
using StockMarket.Web.Extensions;
using StockMarket.Web.Models;
using StockMarket.Web.Models.Alerts;
using System.Diagnostics;

namespace StockMarket.Web.Controllers
{
    public class HomeController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            // TODO: Error page is still default ASP.NET Core error page.
            // Need to refactor to use our own error page and error view model.
            TempData.AddAlert(AlertLevel.Info, "This is a warning alert that will survive a redirect.");
            TempData.AddAlert(AlertLevel.Success, "This is a warning alert that will survive a redirect.");
            TempData.AddAlert(AlertLevel.Danger, "This is a warning alert that will survive a redirect.");
            TempData.AddAlert(AlertLevel.Warning, "This is a warning alert that will survive a redirect.");
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
