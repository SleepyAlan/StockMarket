using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using StockMarket.Infrastructure.Identity;
using StockMarket.Web.Models.Account;

namespace StockMarket.Web.Controllers;

[AllowAnonymous]
[Route("account")]
public sealed class AccountController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ILogger<AccountController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _logger = logger;
    }

    #region Login

    [HttpGet("login")]
    public IActionResult Login(string? returnUrl) => throw new NotImplementedException();
    [HttpPost("login")]
    public Task<IActionResult> Login(LoginInput input) => throw new NotImplementedException();

    #endregion

    #region Register

    [HttpGet("register")]
    public IActionResult Register(string? returnUrl) => throw new NotImplementedException();
    [HttpPost("register")]
    public Task<IActionResult> Register(RegisterInput input) => throw new NotImplementedException();

    #endregion

    #region Logout

    [HttpPost("logout")]
    public Task<IActionResult> Logout() => throw new NotImplementedException();

    #endregion
}
