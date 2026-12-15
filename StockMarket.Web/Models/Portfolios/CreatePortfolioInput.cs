using StockMarket.Domain.Entities;
using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Models.Portfolios;

/// <summary>
/// What the create form posts, with the messages shown when the name is missing or too long. Whether the name is
/// already taken is checked later, by <c>CreatePortfolioHandler</c>, which can see the user's other portfolios.
/// </summary>
/// <remarks>
/// The name is trimmed when set (null becomes empty), so the attributes check the name that would be stored. The
/// limit, and the {1} in its message, come from <see cref="Portfolio.NameMaxLength"/>.
/// </remarks>
public sealed class CreatePortfolioInput
{
    [Required(ErrorMessage = "Enter a name for the portfolio.")]
    [StringLength(Portfolio.NameMaxLength, ErrorMessage = "Keep portfolio names to {1} characters or fewer.")]
    public string Name
    {
        get;
        set => field = value is null ? string.Empty : value.Trim();
    } = string.Empty;
}
