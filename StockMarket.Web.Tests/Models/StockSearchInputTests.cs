using FluentAssertions;
using StockMarket.Web.Models.Shared;
using StockMarket.Web.Models.Stocks;
using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Tests.Models;

public sealed class StockSearchInputTests
{
    #region Query Tests
    [Fact]
    public void Query_AtMaximumLength_IsValid()
    {
        var (isValid, _) = Validate(new StockSearchInput { Query = new string('a', StockSearchFormModel.MaxLength) });

        isValid.Should().BeTrue();
    }

    [Fact]
    public void Query_OverMaximumLength_IsInvalidWithAReadableMessage()
    {
        var (isValid, errors) = Validate(new StockSearchInput { Query = new string('a', StockSearchFormModel.MaxLength + 1) });

        isValid.Should().BeFalse();
        errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be($"Keep searches to {StockSearchFormModel.MaxLength} characters or fewer.");
    }
    #endregion

    #region Helper Methods
    private static (bool IsValid, List<ValidationResult> Errors) Validate(StockSearchInput input)
    {
        var errors = new List<ValidationResult>();
        bool isValid = Validator.TryValidateObject(input, new ValidationContext(input), errors, validateAllProperties: true);
        return (isValid, errors);
    }
    #endregion
}
