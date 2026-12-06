using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Models.Account;

/// <summary>
/// What the registration form posts, with the messages shown when a field is missing, malformed or too long, or
/// when the confirmation doesn't match.
/// </summary>
/// <remarks>
/// The password's minimum length and other rules live only in Identity's options (Program.cs), so they can't
/// drift from what Identity enforces; this form only caps the length.
/// </remarks>
public sealed class RegisterInput
{
    /// <summary>The size of Identity's UserName and Email columns; the email is stored in both.</summary>
    public const int EmailMaxLength = 256;
    /// <summary>
    /// A cap on what gets hashed, so one post can't make the server hash an arbitrarily long string. Well above
    /// the 64 characters NIST asks sites to accept.
    /// </summary>
    public const int PasswordMaxLength = 128;

    /// <summary>
    /// The address to register; it becomes the account's user name as well. Trimmed when set, as in
    /// <see cref="LoginInput.Email"/>.
    /// </summary>
    [Required(ErrorMessage = "Enter your email address.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(EmailMaxLength, ErrorMessage = "Keep email addresses to {1} characters or fewer.")]
    public string Email { get; set => field = value is null ? string.Empty : value.Trim(); } = string.Empty;

    /// <summary>
    /// The new password exactly as typed (never trimmed). Its minimum length comes from Identity's options, not
    /// from an attribute here.
    /// </summary>
    [Required(ErrorMessage = "Enter a password.")]
    [DataType(DataType.Password)]
    [StringLength(PasswordMaxLength, ErrorMessage = "Keep passwords to {1} characters or fewer.")]
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// The password again. With email confirmation off there is no password reset, so this is what catches a typo
    /// that would otherwise lock the person out for good.
    /// </summary>
    [Required(ErrorMessage = "Confirm your password.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm password")]
    [Compare(nameof(Password), ErrorMessage = "The passwords don't match.")]
    public string ConfirmPassword { get; set; } = string.Empty;

    /// <summary>
    /// Where to go after registering, carried through the form in a hidden field. Not validated here: the
    /// controller only follows it when it is a local URL.
    /// </summary>
    public string? ReturnUrl { get; set; }
}
