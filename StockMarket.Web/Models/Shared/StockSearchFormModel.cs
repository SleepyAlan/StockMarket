namespace StockMarket.Web.Models.Shared;

/// <summary>
/// Model for Views/Shared/_StockSearchForm. The partial renders under different page models,
/// so it writes name="q" itself instead of binding with asp-for.
/// </summary>
public sealed record StockSearchFormModel(
    StockSearchFormVariant Variant,
    string IdPrefix,
    string? Value = null,
    string? ErrorMessage = null,
    bool Autofocus = false)
{
    public const string QueryParameter = "q";
    public const int MaxLength = 100;

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    public string InputId => $"{IdPrefix}-stock-search";
    public string ErrorId => $"{InputId}-error";

    public static StockSearchFormModel ForNavbar()
    {
        return new (StockSearchFormVariant.Navbar, "nav");
    } 

    public static StockSearchFormModel ForHero()
    {
        return new (StockSearchFormVariant.Hero, "hero");
    }

    public static StockSearchFormModel ForPage(string? value, string? errorMessage, bool autofocus)
    {
        return new (StockSearchFormVariant.Page, "page", value, errorMessage, autofocus);
    }
}

public enum StockSearchFormVariant
{
    Navbar, // compact, hidden label, no button (Enter submits)
    Hero,   // large, hidden label, button
    Page    // large, visible label, button, field error
}