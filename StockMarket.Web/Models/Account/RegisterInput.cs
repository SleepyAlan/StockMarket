using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Models.Account;

public sealed class RegisterInput
{
    public const int EmailMaxLength = 256;
    public const int PasswordMaxLength = 128;

    [Required(ErrorMessage = "Enter your email address.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(EmailMaxLength, ErrorMessage = "Keep email addresses to {1} characters or fewer.")]
    public string Email { get; set => field = value is null ? string.Empty : value.Trim(); } = string.Empty;

    [Required(ErrorMessage = "Enter a password.")]
    [DataType(DataType.Password)]
    [StringLength(PasswordMaxLength, ErrorMessage = "Keep passwords to {1} characters or fewer.")]
    public string Password { get; set; } = null!;

    [Required(ErrorMessage = "Confirm your password.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm password")]
    [Compare("Password", ErrorMessage = "The passwords don't match.")]
    public string ConfirmPassword { get; set; } = null!;

    public string? ReturnUrl { get; set; }
}
