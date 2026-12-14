using StockMarket.Domain.Entities;
using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Models.Portfolios;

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
