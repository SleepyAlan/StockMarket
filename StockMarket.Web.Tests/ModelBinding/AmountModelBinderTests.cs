using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Primitives;
using StockMarket.Web.ModelBinding;
using System.Globalization;

namespace StockMarket.Web.Tests.ModelBinding;

/// <summary>
/// How a typed amount is read: the same on any server, with a point or a comma for the cents, and refused rather than
/// guessed when it could mean something else.
/// </summary>
public sealed class AmountModelBinderTests
{
    private const string FieldName = "Deposit.Amount";
    private const string Unreadable = "Enter an amount such as 1500 or 1,500.50.";

    private readonly AmountModelBinder _sut = new();

    #region Amounts it reads

    [Theory]
    [InlineData("1500", "1500")]
    [InlineData("1500.5", "1500.5")]
    [InlineData("1500.50", "1500.50")]
    [InlineData(".50", "0.50")]
    [InlineData("  1500  ", "1500")]
    public async Task BindModelAsync_WithAPlainNumber_ReadsIt(string typed, string expected)
    {
        // Arrange
        var context = ContextFor(typed);

        // Act
        await _sut.BindModelAsync(context);

        // Assert
        context.Result.Should().Be(ModelBindingResult.Success(Number(expected)));
        context.ModelState.ErrorCount.Should().Be(0);
    }

    [Theory]
    [InlineData("1,500", "1500")]
    [InlineData("1,500.50", "1500.50")]
    [InlineData("1,234,567.89", "1234567.89")]
    public async Task BindModelAsync_WithCommasBetweenGroupsOfThree_ReadsThemAsSeparators(string typed, string expected)
    {
        // Arrange
        var context = ContextFor(typed);

        // Act
        await _sut.BindModelAsync(context);

        // Assert
        context.Result.Should().Be(ModelBindingResult.Success(Number(expected)));
    }

    [Theory]
    [InlineData("12,50", "12.50")] // MVC's own binder reads this as 1,250
    [InlineData("12,5", "12.5")]
    [InlineData("1500,50", "1500.50")]
    public async Task BindModelAsync_WithOneCommaBeforeOneOrTwoFinalDigits_ReadsADecimalComma(
        string typed, string expected)
    {
        // Arrange: in a region that writes decimals with a comma, a phone's decimal keypad may offer no point
        var context = ContextFor(typed);

        // Act
        await _sut.BindModelAsync(context);

        // Assert
        context.Result.Should().Be(ModelBindingResult.Success(Number(expected)));
    }

    [Theory]
    [InlineData("-50", "-50")]
    [InlineData("12.345", "12.345")]
    public async Task BindModelAsync_WithANumberTheFormWillReject_StillReadsIt(string typed, string expected)
    {
        // Arrange: whether it's a sensible amount is for the input's own rules, which have better messages
        var context = ContextFor(typed);

        // Act
        await _sut.BindModelAsync(context);

        // Assert
        context.Result.Should().Be(ModelBindingResult.Success(Number(expected)));
        context.ModelState.ErrorCount.Should().Be(0);
    }

    [Theory]
    [InlineData("1500.50", "1500.50")]
    [InlineData("1,500.50", "1500.50")]
    [InlineData("12,50", "12.50")]
    public async Task BindModelAsync_OnAServerSetToGerman_ReadsTheSameAmounts(string typed, string expected)
    {
        // Arrange: German swaps the two marks, so parsing in the server's culture reads "1500.50" as 150050. The
        // change lasts only until this method returns, because an async method's culture never reaches its caller.
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        var context = ContextFor(typed);

        // Act
        await _sut.BindModelAsync(context);

        // Assert
        context.Result.Should().Be(ModelBindingResult.Success(Number(expected)));
    }

    #endregion

    #region Nothing typed

    [Theory]
    [InlineData(null)] // the field wasn't posted at all
    [InlineData("")]
    [InlineData("   ")]
    public async Task BindModelAsync_WithNothingTyped_LeavesNullWithoutAnError(string? typed)
    {
        // Arrange
        var context = ContextFor(typed);

        // Act
        await _sut.BindModelAsync(context);

        // Assert: [Required] has the message for this
        context.Result.Model.Should().BeNull();
        context.ModelState.ErrorCount.Should().Be(0);
    }

    #endregion

    #region Text it can't read

    [Theory]
    [InlineData("abc")]
    [InlineData("$1,500")]
    [InlineData("1e5")] // decimal's float style would read 100,000
    [InlineData("1,50,000")] // .NET ignores where the commas sit and would read 150,000
    [InlineData("1.500,50")]
    [InlineData("0,125")] // three decimals after a decimal comma, not 125
    [InlineData("1 500")]
    [InlineData("1,,500")]
    [InlineData("1.5.0")]
    [InlineData("-")]
    [InlineData(".")]
    [InlineData("99999999999999999999999999999999")] // too big for a decimal: a message, not an exception
    public async Task BindModelAsync_WithTextItCantRead_AddsOneErrorAndNoAmount(string typed)
    {
        // Arrange
        var context = ContextFor(typed);

        // Act
        await _sut.BindModelAsync(context);

        // Assert
        context.ModelState[FieldName]!.Errors.Select(error => error.ErrorMessage).Should().Equal(Unreadable);
        context.Result.IsModelSet.Should().BeFalse();
    }

    #endregion

    #region What was typed

    [Theory]
    [InlineData("1,500.50")] // fine in itself: it shows again when the date was wrong
    [InlineData("abc")]
    public async Task BindModelAsync_KeepsWhatWasTypedForTheForm(string typed)
    {
        // Arrange
        var context = ContextFor(typed);

        // Act
        await _sut.BindModelAsync(context);

        // Assert: the input tag helper shows ModelState's attempted value before the model's
        context.ModelState[FieldName]!.AttemptedValue.Should().Be(typed);
    }

    #endregion

    #region Helpers

    /// <summary>What MVC hands the binder for the amount box. Null means the form had no such field.</summary>
    private static DefaultModelBindingContext ContextFor(string? typed)
    {
        var fields = new Dictionary<string, StringValues>();
        if (typed is not null)
        {
            fields[FieldName] = typed;
        }

        return new DefaultModelBindingContext
        {
            ModelName = FieldName,
            ModelMetadata = new EmptyModelMetadataProvider().GetMetadataForType(typeof(decimal?)),
            ModelState = new ModelStateDictionary(),
            ValueProvider = new FormValueProvider(
                BindingSource.Form, new FormCollection(fields), CultureInfo.CurrentCulture)
        };
    }

    private static decimal Number(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    #endregion
}
