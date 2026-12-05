namespace StockMarket.Web.Models.Shared;

/// <summary>Keys for layout-level flags that pages set in ViewData.</summary>
public static class ViewDataKeys
{
    /// <summary>
    /// Set to true by pages that render their own search form, so the navbar doesn't add a second one.
    /// </summary>
    public const string HideNavbarSearch = nameof(HideNavbarSearch);

    /// <summary>
    /// Represents the key used for a return URL value.
    /// </summary>
    public const string ReturnUrl = nameof(ReturnUrl);
}
