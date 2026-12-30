using Microsoft.AspNetCore.Mvc;
using StockMarket.Domain.Entities;
using StockMarket.Web.ModelBinding;
using StockMarket.Web.Validation;
using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Models.Portfolios;

/// <summary>
/// What the deposit form posts, with the messages shown when a field is missing or the amount isn't allowed. Whether
/// the date is allowed depends on today in New York, so the domain checks it and the controller shows its answer.
/// </summary>
/// <remarks>
/// The amount is read by <see cref="AmountModelBinder"/>, the same on any server. Its range has to match
/// <c>PortfolioTransaction.MaxAmount</c>, which an attribute can't refer to as a decimal; a test checks they agree.
/// Both properties are nullable because <c>[Required]</c> never fires on a non-nullable value type, so a blank field
/// would never get "Enter an amount." or "Enter a date."
/// </remarks>
public sealed class RecordDepositInput
{
    [Required(ErrorMessage = "Enter an amount.")]
    [Range(0.01, 999_999_999.99, ErrorMessage = "Enter an amount from 0.01 to 999,999,999.99.")]
    [MaxDecimalPlaces(PortfolioTransaction.AmountDecimalPlaces, ErrorMessage = "Use at most two decimals.")]
    [ModelBinder(typeof(AmountModelBinder))]
    public decimal? Amount { get; set; }

    [Required(ErrorMessage = "Enter a date.")]
    [DataType(DataType.Date)]
    public DateOnly? Date { get; set; }
}
