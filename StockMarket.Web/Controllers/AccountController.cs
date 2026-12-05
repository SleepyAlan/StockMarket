using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using StockMarket.Infrastructure.Identity;
using StockMarket.Web.Extensions;
using StockMarket.Web.Models.Account;
using StockMarket.Web.Models.Alerts;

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
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated ?? false)
        {
            return RedirectToLocal(returnUrl);
        }
        return View(new LoginInput { ReturnUrl = returnUrl });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginInput input)
    {
        if (!ModelState.IsValid) return View(input);
        
        var result = await _signInManager.PasswordSignInAsync(
            userName: input.Email,
            password: input.Password, 
            isPersistent: input.RememberMe, 
            lockoutOnFailure: true);

        if (result.Succeeded) return RedirectToLocal(input.ReturnUrl);

        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "Too many failed attempts. Try again in a few minutes.");
            _logger.LogWarning("User account locked out.");
            return View(input);
        }
        
        ModelState.AddModelError(string.Empty, "The email or password is incorrect.");
        return View(input);
    }

    #endregion

    #region Register

    [HttpGet("register")]
    public IActionResult Register(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated ?? false)
        {
            return RedirectToLocal(returnUrl);
        }
        return View(new RegisterInput { ReturnUrl = returnUrl });
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterInput input)
    {
        if (!ModelState.IsValid) return View(input);

        var user = new ApplicationUser
        {
            UserName = input.Email,
            Email = input.Email
        };

        var result = await _userManager.CreateAsync(user, input.Password);

        if (result.Succeeded)
        {
            _logger.LogInformation("User created a new account with password. User id: {UserId}", user.Id);
            await _signInManager.SignInAsync(user, isPersistent: false);
            TempData.AddAlert(AlertLevel.Success, "Account created. You're logged in.");
            return RedirectToLocal(input.ReturnUrl);
        }

        ModelState.AddIdentityErrors(result.Errors);
        return View(input);
    }

    #endregion

    #region Logout

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        TempData.AddAlert(AlertLevel.Info, "You've logged out.");
        return RedirectToAction("Index", "Home");
    }

    #endregion

    #region Helpers

    private IActionResult RedirectToLocal(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }
        return RedirectToAction("Index", "Home");
    }

    #endregion
}
