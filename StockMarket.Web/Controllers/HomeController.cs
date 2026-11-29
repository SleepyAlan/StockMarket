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
    }
}
