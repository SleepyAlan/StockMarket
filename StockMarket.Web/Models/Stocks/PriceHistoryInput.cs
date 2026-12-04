using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Models.Stocks;

public sealed class PriceHistoryInput
{
    [AllowedValues("1M", "3M", "1Y", "5Y", ErrorMessage = "Range must be 1M, 3M, 1Y or 5Y.")]
    public string Range { get; set; } = "1M";
    public bool Adjusted { get; set; } = true;
}
