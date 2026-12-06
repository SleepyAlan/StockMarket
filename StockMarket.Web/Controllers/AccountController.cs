using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using StockMarket.Infrastructure.Identity;
using StockMarket.Web.Extensions;
using StockMarket.Web.Models.Account;
using StockMarket.Web.Models.Alerts;

namespace StockMarket.Web.Controllers;

/// <summary>
/// Registering, logging in and logging out. Shows the two forms, passes credentials to ASP.NET Core Identity,
/// and sets or clears the sign-in cookie; Identity owns password hashing, lockout and storage.
/// </summary>
/// <remarks>
/// Uses Identity's managers directly instead of an Application port: signing in writes a cookie, which is HTTP
/// work, and the use cases only need to know who the user is, through <c>ICurrentUserService</c>.
/// The global antiforgery filter covers every POST here. <see cref="AllowAnonymousAttribute"/> changes nothing
/// today, but keeps the forms reachable if a fallback authorization policy is added.
/// </remarks>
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

    /// <summary>
    /// GET /account/login: the log-in form. A visitor who is already signed in goes straight on to
    /// <paramref name="returnUrl"/>, or home.
    /// </summary>
    /// <param name="returnUrl">Where to go after logging in. Only a local URL is ever followed.</param>
    [HttpGet("login")]
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated ?? false)
        {
            return RedirectToLocal(returnUrl);
        }
        return View(new LoginInput { ReturnUrl = returnUrl });
    }

    /// <summary>
    /// POST /account/login: checks the email and password with Identity. On success the sign-in cookie is set and
    /// the visitor is redirected to the return URL, or home.
    /// </summary>
    /// <remarks>
    /// The cookie is only read on the next request, so a successful sign-in always ends in a redirect.
    /// Lockout is on: the fifth wrong password in a row locks the account for five minutes. An unknown email and a
    /// wrong password get the same message, so the form doesn't reveal which emails have accounts.
    /// </remarks>
    /// <returns>A redirect when signed in; otherwise the form again with a form-level error.</returns>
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

    /// <summary>
    /// GET /account/register: the registration form. A visitor who is already signed in goes straight on to
    /// <paramref name="returnUrl"/>, or home.
    /// </summary>
    /// <param name="returnUrl">Where to go after registering. Only a local URL is ever followed.</param>
    [HttpGet("register")]
    public IActionResult Register(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated ?? false)
        {
            return RedirectToLocal(returnUrl);
        }
        return View(new RegisterInput { ReturnUrl = returnUrl });
    }

    /// <summary>
    /// POST /account/register: creates the account, with the email as its user name, signs the new user in and
    /// redirects to the return URL, or home, with a "you're logged in" alert.
    /// </summary>
    /// <remarks>
    /// Identity checks the password against the policy in Program.cs and the email for duplicates;
    /// <see cref="IdentityErrorExtensions.AddIdentityErrors"/> shows each error next to the field that caused it.
    /// Email confirmation is off, so the new account can be used at once.
    /// </remarks>
    /// <returns>A redirect when the account is created; otherwise the form again with the errors.</returns>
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

    /// <summary>
    /// POST /account/logout: clears the sign-in cookie and redirects home with a confirmation. A POST with an
    /// antiforgery token, so another site can't log a visitor out with a link or an image.
    /// </summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        TempData.AddAlert(AlertLevel.Info, "You've logged out.");
        return RedirectToAction("Index", "Home");
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Follows <paramref name="returnUrl"/> only when it points into this site; anything else goes home.
    /// </summary>
    /// <remarks>
    /// Prevents open redirects: <c>https://evil.example</c>, <c>//evil.example</c> and
    /// <c>/\evil.example</c> all fail <c>Url.IsLocalUrl</c>. Checking first also matters because
    /// <see cref="ControllerBase.LocalRedirect(string)"/> throws for a URL that isn't local.
    /// </remarks>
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
