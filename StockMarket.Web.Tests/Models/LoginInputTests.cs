using FluentAssertions;
using StockMarket.Web.Models.Account;
using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Tests.Models;

public sealed class LoginInputTests
{
    private const string ValidEmail = "alan@example.test";
    private const string AnyPassword = "any password will do";

    [Fact]
    public void Validate_WithEmailAndPassword_IsValid()
    {
        // Arrange
        var input = new LoginInput { Email = ValidEmail, Password = AnyPassword };

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    #region Email Tests

    [Fact]
    public void Email_WhenEmpty_HasRequiredMessage()
    {
        // Arrange
        var input = new LoginInput { Email = "", Password = AnyPassword };

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(LoginInput.Email)).Should().Equal("Enter your email address.");
    }

    [Fact]
    public void Email_WhenNotAnEmailAddress_HasFormatMessage()
    {
        // Arrange
        var input = new LoginInput { Email = "not-an-email", Password = AnyPassword };

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(LoginInput.Email)).Should().Equal("Enter a valid email address.");
    }

    [Fact]
    public void Email_WithSurroundingSpaces_IsTrimmed()
    {
        // Act: phone keyboards often add a space after an autocompleted address
        var input = new LoginInput { Email = "  alan@example.test  " };

        // Assert
        input.Email.Should().Be("alan@example.test");
    }

    [Fact]
    public void Email_WhenSetToNull_BecomesEmpty()
    {
        // Act: model binding sets null for an empty field
        var input = new LoginInput { Email = null! };

        // Assert
        input.Email.Should().BeEmpty();
    }

    #endregion

    #region Password Tests

    [Fact]
    public void Password_WhenEmpty_HasRequiredMessage()
    {
        // Arrange
        var input = new LoginInput { Email = ValidEmail, Password = "" };

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(LoginInput.Password)).Should().Equal("Enter your password.");
    }

    [Fact]
    public void Password_WithSurroundingSpaces_IsKeptAsTyped()
    {
        // Act: spaces are legal in passphrases
        var input = new LoginInput { Password = "  my pass phrase  " };

        // Assert
        input.Password.Should().Be("  my pass phrase  ");
    }

    #endregion

    #region Helper Methods

    private static (bool IsValid, List<ValidationResult> Errors) Validate(LoginInput input)
    {
        var errors = new List<ValidationResult>();
        bool isValid = Validator.TryValidateObject(input, new ValidationContext(input), errors, validateAllProperties: true);
        return (isValid, errors);
    }

    private static IEnumerable<string?> MessagesFor(IEnumerable<ValidationResult> errors, string member) =>
        errors.Where(error => error.MemberNames.Contains(member)).Select(error => error.ErrorMessage);

    #endregion
}
