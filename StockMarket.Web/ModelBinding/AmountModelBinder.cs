using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.Globalization;
using System.Text.RegularExpressions;

namespace StockMarket.Web.ModelBinding;

/// <summary>
/// Reads the deposit form's amount the same way on any server: "1500", "1,500.50" and ".50" with a point, or "12,50"
/// with a decimal comma, the only way to type twelve-fifty on an iPhone set to a comma region. Text it can't read
/// gets the error "Enter an amount such as 1500 or 1,500.50."
/// </summary>
/// <remarks>
/// Applied with <c>[ModelBinder]</c> on <c>RecordDepositInput.Amount</c>. MVC's own binder parses in the server's
/// culture and ignores where commas sit, so on an English server it would read "12,50" as 1,250. This only reads the
/// number; whether it's allowed (positive, whole cents, under the limit) is for the input's attributes. What was
/// typed stays in the form.
/// </remarks>
public sealed class AmountModelBinder : IModelBinder
{
    private const string ErrorMessage =
        "Enter an amount such as 1500 or 1,500.50.";

    /// <summary>
    /// The accepted shapes, each with an optional leading minus: plain digits, or comma-separated groups of three
    /// whose first group has 1 to 3 digits and doesn't start with 0, either with an optional decimal part; a decimal
    /// part alone (".50"); or digits, one comma and one or two final digits, read as a decimal comma ("12,50").
    /// </summary>
    private static readonly Regex ValidAmountPattern = new(
        @"\A-?(?:\d+(?:\.\d+)?|\.\d+|[1-9]\d{0,2}(?:,\d{3})+(?:\.\d+)?|\d+,\d{1,2})\z",
        RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(100));

    /// <inheritdoc/>
    /// <remarks>
    /// Nothing posted, or only spaces: null and no error, so <c>[Required]</c> gives its own message. Text longer than
    /// 64 characters, in another shape, or too large for a decimal gets the one error message. Bad text never
    /// throws.
    /// </remarks>
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var valueResult = bindingContext.ValueProvider.GetValue(
            bindingContext.ModelName);

        // Preserve the original input for redisplay.
        bindingContext.ModelState.SetModelValue(
            bindingContext.ModelName,
            valueResult);

        if (valueResult == ValueProviderResult.None)
        {
            bindingContext.Result = ModelBindingResult.Success(null);
            return Task.CompletedTask;
        }

        var input = valueResult.FirstValue;

        if (string.IsNullOrWhiteSpace(input))
        {
            bindingContext.Result = ModelBindingResult.Success(null);
            return Task.CompletedTask;
        }

        input = input.Trim();

        // Reject unreasonable input lengths before parsing.
        if (input.Length > 64 || !IsValidFormat(input))
        {
            AddBindingError(bindingContext);
            return Task.CompletedTask;
        }

        var normalized = NormalizeAmount(input);

        if (!decimal.TryParse(
                normalized,
                NumberStyles.AllowLeadingSign |
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var amount))
        {
            AddBindingError(bindingContext);
            return Task.CompletedTask;
        }

        bindingContext.Result = ModelBindingResult.Success(amount);

        return Task.CompletedTask;
    }

    /// <summary>Whether the text has one of the accepted shapes. A regex timeout counts as no.</summary>
    private static bool IsValidFormat(string input)
    {
        try
        {
            return ValidAmountPattern.IsMatch(input);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    /// <summary>An accepted shape in invariant form: a decimal comma becomes a point, and group commas go.</summary>
    private static string NormalizeAmount(string input)
    {
        if (!input.Contains(','))
            return input;

        var lastComma = input.LastIndexOf(',');

        // One or two digits after a single comma:
        // decimal comma, e.g. 12,50 or 1500,5.
        if (!input.Contains('.') &&
            input.IndexOf(',') == lastComma &&
            input.Length - lastComma - 1 is 1 or 2)
        {
            return input[..lastComma] + "." + input[(lastComma + 1)..];
        }

        // Otherwise, valid commas are thousands separators.
        return input.Replace(",", string.Empty);
    }

    /// <summary>Records the one message for text that can't be read, and leaves the amount unbound.</summary>
    private static void AddBindingError(ModelBindingContext context)
    {
        context.ModelState.AddModelError(
            context.ModelName,
            ErrorMessage);

        context.Result = ModelBindingResult.Failed();
    }
}