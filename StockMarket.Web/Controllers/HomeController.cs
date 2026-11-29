using Microsoft.AspNetCore.Mvc;

namespace StockMarket.Web.Controllers;

public class HomeController : Controller
{
    public IActionResult Index()
    {
        return View();
    }
}
