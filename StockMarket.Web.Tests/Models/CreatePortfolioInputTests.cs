using FluentAssertions;
using StockMarket.Domain.Entities;
using StockMarket.Web.Models.Portfolios;
using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Tests.Models;

public sealed class CreatePortfolioInputTests
{
    private const string NameRequired = "Enter a name for the portfolio.";
    private const string NameTooLong = "Keep portfolio names to 100 characters or fewer.";

    [Fact]
    public void Validate_WithName_IsValid()
    {
        // Arrange
        var input = new CreatePortfolioInput { Name = "Retirement" };

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    #region Name Tests

    [Fact]
    public void Name_ByDefault_IsEmpty()
    {
        // Act
        var input = new CreatePortfolioInput();

        // Assert
        input.Name.Should().BeEmpty();
    }

    [Fact]
    public void Name_WhenSet_IsTrimmed()
    {
        // Act
        var input = new CreatePortfolioInput { Name = "  Retirement  " };

        // Assert
        input.Name.Should().Be("Retirement");
    }

    [Fact]
    public void Name_WhenSetToNull_BecomesEmpty()
    {
        // Act: model binding sets null when the field is posted empty
        var input = new CreatePortfolioInput { Name = null! };

        // Assert
        input.Name.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Name_WhenMissingOrBlank_HasRequiredMessage(string? name)
    {
        // Arrange
        var input = new CreatePortfolioInput { Name = name! };

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(CreatePortfolioInput.Name)).Should().Equal(NameRequired);
    }

    [Fact]
    public void Name_AtMaximumLength_IsValid()
    {
        // Arrange
        var input = new CreatePortfolioInput { Name = new string('a', Portfolio.NameMaxLength) };

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    [Fact]
    public void Name_AtMaximumLengthWithSurroundingSpaces_IsValid()
    {
        // Arrange: the setter trims before validation reads the value, so the spaces don't count
        var input = new CreatePortfolioInput { Name = "  " + new string('a', Portfolio.NameMaxLength) + "  " };

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    [Fact]
    public void Name_OverMaximumLength_HasLengthMessage()
    {
        // Arrange
        var input = new CreatePortfolioInput { Name = new string('a', Portfolio.NameMaxLength + 1) };

        // Act
        var (_, errors) = Validate(input);

        // Assert: the message's {1} is filled in with Portfolio.NameMaxLength
        MessagesFor(errors, nameof(CreatePortfolioInput.Name)).Should().Equal(NameTooLong);
    }

    #endregion

    private static (bool IsValid, List<ValidationResult> Errors) Validate(CreatePortfolioInput input)
    {
        var errors = new List<ValidationResult>();
        var isValid = Validator.TryValidateObject(
            input, new ValidationContext(input), errors, validateAllProperties: true);
        return (isValid, errors);
    }

    private static IEnumerable<string?> MessagesFor(IEnumerable<ValidationResult> errors, string member) =>
        errors.Where(error => error.MemberNames.Contains(member)).Select(error => error.ErrorMessage);
}
