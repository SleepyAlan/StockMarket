using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using StockMarket.Domain.Entities;
using StockMarket.Web.ModelBinding;
using StockMarket.Web.Models.Portfolios;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;

namespace StockMarket.Web.Tests.Models;

public sealed class RecordDepositInputTests
{
    private const string AmountRequired = "Enter an amount.";
    private const string AmountOutOfRange = "Enter an amount from 0.01 to 999,999,999.99.";
    private const string TooManyDecimals = "Use at most two decimals.";
    private const string DateRequired = "Enter a date.";

    private static readonly DateOnly AnyDate = new(2026, 12, 15);

    [Fact]
    public void Validate_WithAmountAndDate_IsValid()
    {
        // Arrange
        var input = new RecordDepositInput { Amount = 1500.50m, Date = AnyDate };

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    #region Amount Tests

    [Fact]
    public void Amount_WhenMissing_HasOnlyTheRequiredMessage()
    {
        // Arrange
        var input = new RecordDepositInput { Amount = null, Date = AnyDate };

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(RecordDepositInput.Amount)).Should().Equal(AmountRequired);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-50")]
    [InlineData("1000000000")]
    public void Amount_OutsideTheRange_HasRangeMessage(string amount)
    {
        // Arrange
        var input = new RecordDepositInput { Amount = Number(amount), Date = AnyDate };

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(RecordDepositInput.Amount)).Should().Equal(AmountOutOfRange);
    }

    [Fact]
    public void Amount_OfOneCent_IsValid()
    {
        // Arrange
        var input = new RecordDepositInput { Amount = 0.01m, Date = AnyDate };

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    [Fact]
    public void Amount_AtTheDomainsMaximum_IsValid()
    {
        // Arrange: [Range] takes its decimal limits as text, so it can't read the domain's constant. This test and the
        // next one keep the two equal: were the form to allow more, the domain would throw and the visitor would see
        // an error page.
        var input = new RecordDepositInput { Amount = PortfolioTransaction.MaxAmount, Date = AnyDate };

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    [Fact]
    public void Amount_ACentOverTheDomainsMaximum_HasRangeMessage()
    {
        // Arrange
        var input = new RecordDepositInput { Amount = PortfolioTransaction.MaxAmount + 0.01m, Date = AnyDate };

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(RecordDepositInput.Amount)).Should().Equal(AmountOutOfRange);
    }

    [Fact]
    public void Amount_OnAServerSetToGerman_HasTheSameRange()
    {
        // Arrange: in German "0.01" is the number 1, so limits parsed in the server's culture would refuse 50 cents.
        // A fresh attribute, because each one parses its limits once, and Validator's copy may already have.
        var range = typeof(RecordDepositInput).GetProperty(nameof(RecordDepositInput.Amount))!
            .GetCustomAttribute<RangeAttribute>()!;
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");

        try
        {
            // Act and assert
            range.IsValid(0.50m).Should().BeTrue();
            range.IsValid(1_000_000_000m).Should().BeFalse();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Amount_WithThreeDecimals_HasDecimalsMessage()
    {
        // Arrange
        var input = new RecordDepositInput { Amount = 12.345m, Date = AnyDate };

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(RecordDepositInput.Amount)).Should().Equal(TooManyDecimals);
    }

    [Fact]
    public void Amount_IsReadByTheAmountModelBinder()
    {
        // Assert: without the attribute MVC's own binder reads "12,50" as 1,250, and nothing else here would notice
        typeof(RecordDepositInput).GetProperty(nameof(RecordDepositInput.Amount))!
            .Should().BeDecoratedWith<ModelBinderAttribute>(
                attribute => attribute.BinderType == typeof(AmountModelBinder));
    }

    #endregion

    #region Date Tests

    [Fact]
    public void Date_WhenMissing_HasRequiredMessage()
    {
        // Arrange
        var input = new RecordDepositInput { Amount = 1500m, Date = null };

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(RecordDepositInput.Date)).Should().Equal(DateRequired);
    }

    [Fact]
    public void Date_InTheFuture_IsValidHere()
    {
        // Arrange: which dates are allowed depends on today in New York, so the domain decides
        var input = new RecordDepositInput { Amount = 1500m, Date = DateOnly.MaxValue };

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    #endregion

    #region Helper Methods

    private static (bool IsValid, List<ValidationResult> Errors) Validate(RecordDepositInput input)
    {
        var errors = new List<ValidationResult>();
        var isValid = Validator.TryValidateObject(
            input, new ValidationContext(input), errors, validateAllProperties: true);
        return (isValid, errors);
    }

    private static IEnumerable<string?> MessagesFor(IEnumerable<ValidationResult> errors, string member) =>
        errors.Where(error => error.MemberNames.Contains(member)).Select(error => error.ErrorMessage);

    private static decimal Number(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    #endregion
}
