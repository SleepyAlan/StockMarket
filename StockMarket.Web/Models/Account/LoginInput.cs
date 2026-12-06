using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Models.Account;

/// <summary>
/// What the log-in form posts, with the messages shown when a field is missing or isn't an email address.
/// </summary>
/// <remarks>
/// Checks shape only. Whether the email and password match an account is decided by Identity, in
/// <c>AccountController.Login</c>.
/// </remarks>
public sealed class LoginInput
{
    /// <summary>
    /// The email the account was registered with, which is also its user name. Trimmed when set, because phone
    /// keyboards often add a space after an autocompleted address; an empty field (bound as null) becomes "".
    /// </summary>
    [Required(ErrorMessage = "Enter your email address.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    public string Email { get; set => field = value is null ? string.Empty : value.Trim(); } = string.Empty;

    /// <summary>The password exactly as typed. Never trimmed: spaces are legal in passphrases.</summary>
    [Required(ErrorMessage = "Enter your password.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    /// <summary>When ticked, the sign-in cookie outlives the browser session (a persistent cookie).</summary>
    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }

    /// <summary>
    /// Where to go after logging in, carried through the form in a hidden field. Not validated here: the
    /// controller only follows it when it is a local URL.
    /// </summary>
    public string? ReturnUrl { get; set; }
}
