using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Validation;

/// <summary>
/// Valid when a decimal has at most <see cref="Places"/> decimal places, judged by value: with 2, 12.5 and 12.500
/// pass and 12.345 fails. Null passes, so <c>[Required]</c> reports a missing value on its own.
/// </summary>
/// <remarks>
/// For decimals: deposit amounts now (2), share quantities later (6). Any other type throws, because that's a
/// mistake in the model, not bad input.
/// </remarks>
public sealed class MaxDecimalPlacesAttribute : ValidationAttribute
{
    /// <summary>The most decimal places allowed.</summary>
    public int Places { get; }

    /// <summary>Allows at most <paramref name="places"/> decimal places, such as 2 for whole cents.</summary>
    public MaxDecimalPlacesAttribute(int places)
    {
        Places = places;
    }

    /// <inheritdoc/>
    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }
        if (value is not decimal decimalValue)
        {
            throw new InvalidCastException($"The {nameof(MaxDecimalPlacesAttribute)} can only be applied to decimal values.");
        }

        return decimalValue == decimal.Round(decimalValue, Places);
    }
}
