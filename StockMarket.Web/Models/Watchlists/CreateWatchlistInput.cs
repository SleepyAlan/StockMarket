using StockMarket.Domain.Entities;
using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Models.Watchlists;

/// <summary>
/// What the create form posts, with the messages shown when the name is missing or too long. Whether the name is
/// already taken is checked later, by <c>CreateWatchlistHandler</c>, which can see the user's other watchlists.
/// </summary>
public sealed class CreateWatchlistInput
{
    /// <summary>
    /// The new watchlist's name. Trimmed when set (null becomes empty), so the attributes check the name that would be
    /// stored. The limit, and the {1} in its message, come from <see cref="Watchlist.NameMaxLength"/>.
    /// </summary>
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
