namespace StockMarket.Web.Models.Shared;

/// <summary>Keys for layout-level flags that pages set in ViewData.</summary>
public static class ViewDataKeys
{
    /// <summary>
    /// Set to true by pages that render their own search form, so the navbar doesn't add a second one.
    /// </summary>
    public const string HideNavbarSearch = nameof(HideNavbarSearch);

    /// <summary>
    /// Set by the log-in and register pages to the return URL they carry, so the navbar's Log in and Register
    /// links pass it along instead of pointing back at the account page.
    /// </summary>
    public const string ReturnUrl = nameof(ReturnUrl);
}
