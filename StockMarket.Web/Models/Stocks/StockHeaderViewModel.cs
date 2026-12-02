namespace StockMarket.Web.Models.Stocks;

public class StockHeaderViewModel
{
    public required string Symbol { get; init; }
    public required string Mic { get; init; }
    public required string ExchangeName { get; init; }
    public required string Currency { get; init; }
    public required string DisplayName { get; init; }
    public string? LogoUrl { get; init; }
    public string Initial =>
        DisplayName.FirstOrDefault(char.IsLetterOrDigit) is char s and not default(char)
            ? char.ToUpperInvariant(s).ToString() :
        Symbol.FirstOrDefault(char.IsLetterOrDigit) is char x and not default(char)
            ? char.ToUpperInvariant(x).ToString() : string.Empty;
    public string PageTitle => Symbol != DisplayName ? $"{DisplayName} ({Symbol})" : Symbol;
}
