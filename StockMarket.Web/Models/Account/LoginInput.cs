namespace StockMarket.Web.Models.Account;

public sealed class LoginInput
{
    public string Email { get; set; }       // trimmed when set; null becomes ""
    public string Password { get; set; }
    public bool RememberMe { get; set; }    // Display name "Remember me"
    public string? ReturnUrl { get; set; }
}
