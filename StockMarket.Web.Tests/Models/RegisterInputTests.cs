using FluentAssertions;
using StockMarket.Web.Models.Account;
using System.ComponentModel.DataAnnotations;

namespace StockMarket.Web.Tests.Models;

public sealed class RegisterInputTests
{
    private const string Domain = "@example.test";
    private const string ValidEmail = "alan" + Domain;
    private const string ValidPassword = "correct horse battery staple";

    [Fact]
    public void Validate_WithMatchingPasswords_IsValid()
    {
        // Arrange
        var input = Input();

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    [Fact]
    public void MaxLengths_AreIdentityColumnSizeAndPasswordCap()
    {
        // Assert: 256 is the size of Identity's UserName and Email columns
        RegisterInput.EmailMaxLength.Should().Be(256);
        RegisterInput.PasswordMaxLength.Should().Be(128);
    }

    #region Email Tests

    [Fact]
    public void Email_WhenEmpty_HasRequiredMessage()
    {
        // Arrange
        var input = Input(email: "");

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(RegisterInput.Email)).Should().Equal("Enter your email address.");
    }

    [Fact]
    public void Email_WhenNotAnEmailAddress_HasFormatMessage()
    {
        // Arrange
        var input = Input(email: "not-an-email");

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(RegisterInput.Email)).Should().Equal("Enter a valid email address.");
    }

    [Fact]
    public void Email_AtMaximumLength_IsValid()
    {
        // Arrange
        var input = Input(email: EmailOfLength(RegisterInput.EmailMaxLength));

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    [Fact]
    public void Email_OverMaximumLength_HasLengthMessage()
    {
        // Arrange
        var input = Input(email: EmailOfLength(RegisterInput.EmailMaxLength + 1));

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(RegisterInput.Email))
            .Should().Equal("Keep email addresses to 256 characters or fewer.");
    }

    [Fact]
    public void Email_WithSurroundingSpaces_IsTrimmed()
    {
        // Act
        var input = Input(email: "  " + ValidEmail + "  ");

        // Assert
        input.Email.Should().Be(ValidEmail);
    }

    #endregion

    #region Password Tests

    [Fact]
    public void Password_WhenEmpty_HasRequiredMessage()
    {
        // Arrange
        var input = Input(password: "", confirmPassword: "");

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(RegisterInput.Password)).Should().Equal("Enter a password.");
    }

    [Fact]
    public void Password_AtMaximumLength_IsValid()
    {
        // Arrange
        var password = new string('a', RegisterInput.PasswordMaxLength);
        var input = Input(password: password, confirmPassword: password);

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    [Fact]
    public void Password_OverMaximumLength_HasLengthMessage()
    {
        // Arrange
        var password = new string('a', RegisterInput.PasswordMaxLength + 1);
        var input = Input(password: password, confirmPassword: password);

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(RegisterInput.Password))
            .Should().Equal("Keep passwords to 128 characters or fewer.");
    }

    [Fact]
    public void Password_ShorterThanIdentitysMinimum_IsValidHere()
    {
        // Arrange: the minimum length belongs to Identity's options, not to the form
        var input = Input(password: "short", confirmPassword: "short");

        // Act
        var (isValid, _) = Validate(input);

        // Assert
        isValid.Should().BeTrue();
    }

    [Fact]
    public void Password_WithSurroundingSpaces_IsKeptAsTyped()
    {
        // Act: spaces are legal in passphrases
        var input = Input(password: "  my pass phrase  ");

        // Assert
        input.Password.Should().Be("  my pass phrase  ");
    }

    #endregion

    #region ConfirmPassword Tests

    [Fact]
    public void ConfirmPassword_WhenEmpty_HasOnlyTheRequiredMessage()
    {
        // Arrange
        var input = Input(confirmPassword: "");

        // Act
        var (_, errors) = Validate(input);

        // Assert: required runs first, so the mismatch isn't reported as well
        MessagesFor(errors, nameof(RegisterInput.ConfirmPassword)).Should().Equal("Confirm your password.");
    }

    [Fact]
    public void ConfirmPassword_WhenDifferent_HasMismatchMessage()
    {
        // Arrange
        var input = Input(confirmPassword: "a different pass phrase");

        // Act
        var (_, errors) = Validate(input);

        // Assert
        MessagesFor(errors, nameof(RegisterInput.ConfirmPassword)).Should().Equal("The passwords don't match.");
    }

    #endregion

    #region Helper Methods

    private static RegisterInput Input(
        string email = ValidEmail,
        string password = ValidPassword,
        string? confirmPassword = null) =>
        new()
        {
            Email = email,
            Password = password,
            ConfirmPassword = confirmPassword ?? password
        };

    private static string EmailOfLength(int length) => new string('a', length - Domain.Length) + Domain;

    private static (bool IsValid, List<ValidationResult> Errors) Validate(RegisterInput input)
    {
        var errors = new List<ValidationResult>();
        bool isValid = Validator.TryValidateObject(input, new ValidationContext(input), errors, validateAllProperties: true);
        return (isValid, errors);
    }

    private static IEnumerable<string?> MessagesFor(IEnumerable<ValidationResult> errors, string member) =>
        errors.Where(error => error.MemberNames.Contains(member)).Select(error => error.ErrorMessage);

    #endregion
}
