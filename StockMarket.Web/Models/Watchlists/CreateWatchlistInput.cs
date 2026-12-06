using StockMarket.Domain.Entities;
using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Models.Watchlists;

public sealed class CreateWatchlistInput
{
    [Required(ErrorMessage = "Enter a name for the watchlist.")]
    [StringLength(Watchlist.NameMaxLength, ErrorMessage = "Keep watchlist names to {1} characters or fewer.")]
    public string Name
    {
        get;
        set => field = value is null
            ? string.Empty
            : value.Trim();
    } = string.Empty;
}
