using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Models.Stocks;

/// <summary>
/// Query-string input for the price-history API, e.g. <c>?range=1Y&amp;adjusted=false</c>. A missing value keeps its
/// default; an invalid one is a 400 from <c>[ApiController]</c> before the action runs.
/// </summary>
public sealed class PriceHistoryInput
{
    /// <summary>
    /// The chart's range button: "1M", "3M", "1Y" or "5Y", matched exactly (case-sensitive).
    /// <see cref="StockMarket.Web.Mapping.PriceHistoryRange"/> turns it into a date window.
    /// </summary>
    [AllowedValues("1M", "3M", "1Y", "5Y", ErrorMessage = "Range must be 1M, 3M, 1Y or 5Y.")]
    public string Range { get; set; } = "1M";

    /// <summary>
    /// <see langword="true"/> (the default) for prices adjusted for splits, dividends and spin-offs;
    /// <see langword="false"/> for prices as they traded.
    /// </summary>
    public bool Adjusted { get; set; } = true;
}
