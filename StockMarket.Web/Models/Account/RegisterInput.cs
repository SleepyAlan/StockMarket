namespace StockMarket.Web.Models.Account;

public sealed class RegisterInput
{
    public const int EmailMaxLength = 256;      // Identity's UserName and Email columns
    public const int PasswordMaxLength = 128;

    public string Email { get; set; }           // trimmed when set, as in LoginInput
    public string Password { get; set; }
    public string ConfirmPassword { get; set; } // Display name "Confirm password"
    public string? ReturnUrl { get; set; }
}
