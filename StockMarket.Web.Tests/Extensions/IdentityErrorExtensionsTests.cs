using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using StockMarket.Web.Extensions;

namespace StockMarket.Web.Tests.Extensions;

public sealed class IdentityErrorExtensionsTests
{
    private const string DuplicateEmail = "An account with this email already exists.";
    private const string InvalidEmail = "Enter a valid email address.";

    private readonly ModelStateDictionary _modelState = new();

    #region Email Codes

    [Fact]
    public void AddIdentityErrors_DuplicateUserName_AddsOurMessageToEmail()
    {
        // Arrange: Identity's wording says "Username", which the form never calls it
        var errors = new[] { Error("DuplicateUserName", "Username 'alan@example.test' is already taken.") };

        // Act
        _modelState.AddIdentityErrors(errors);

        // Assert
        MessagesFor("Email").Should().Equal(DuplicateEmail);
        _modelState.Keys.ToArray().Should().Equal("Email");
    }

    [Fact]
    public void AddIdentityErrors_DuplicateUserNameAndDuplicateEmail_AddsTheMessageOnce()
    {
        // Arrange: with RequireUniqueEmail on, Identity reports both for one address
        var errors = new[]
        {
            Error("DuplicateUserName", "Username 'alan@example.test' is already taken."),
            Error("DuplicateEmail", "Email 'alan@example.test' is already taken.")
        };

        // Act
        _modelState.AddIdentityErrors(errors);

        // Assert
        MessagesFor("Email").Should().Equal(DuplicateEmail);
    }

    [Theory]
    [InlineData("InvalidUserName")]
    [InlineData("InvalidEmail")]
    public void AddIdentityErrors_InvalidUserNameOrEmail_AddsValidEmailMessageToEmail(string code)
    {
        // Arrange
        var errors = new[] { Error(code, "Username 'o'brien@example.test' is invalid, can only contain letters or digits.") };

        // Act
        _modelState.AddIdentityErrors(errors);

        // Assert
        MessagesFor("Email").Should().Equal(InvalidEmail);
        _modelState.Keys.ToArray().Should().Equal("Email");
    }

    [Fact]
    public void AddIdentityErrors_TranslatedDescription_StillMapsByCode()
    {
        // Arrange: descriptions are display text that an IdentityErrorDescriber can reword or translate
        var errors = new[] { Error("DuplicateUserName", "Le nom d'utilisateur est déjà utilisé.") };

        // Act
        _modelState.AddIdentityErrors(errors);

        // Assert
        MessagesFor("Email").Should().Equal(DuplicateEmail);
    }

    #endregion

    #region Password Codes

    [Theory]
    [InlineData("PasswordTooShort", "Passwords must be at least 15 characters.")]
    [InlineData("PasswordRequiresDigit", "Passwords must have at least one digit ('0'-'9').")]
    public void AddIdentityErrors_PasswordCode_AddsIdentityDescriptionToPassword(string code, string description)
    {
        // Arrange
        var errors = new[] { Error(code, description) };

        // Act
        _modelState.AddIdentityErrors(errors);

        // Assert: Identity's text states the configured rule, so it's shown as is
        MessagesFor("Password").Should().Equal(description);
        _modelState.Keys.ToArray().Should().Equal("Password");
    }

    [Fact]
    public void AddIdentityErrors_TwoPasswordCodes_AddsBothInOrder()
    {
        // Arrange
        var errors = new[]
        {
            Error("PasswordTooShort", "Passwords must be at least 15 characters."),
            Error("PasswordRequiresDigit", "Passwords must have at least one digit ('0'-'9').")
        };

        // Act
        _modelState.AddIdentityErrors(errors);

        // Assert
        MessagesFor("Password").Should().Equal(
            "Passwords must be at least 15 characters.",
            "Passwords must have at least one digit ('0'-'9').");
    }

    #endregion

    #region Other Codes and Arguments

    [Fact]
    public void AddIdentityErrors_UnknownCode_AddsDescriptionAtFormLevel()
    {
        // Arrange
        var errors = new[] { Error("ConcurrencyFailure", "Optimistic concurrency failure, object has been modified.") };

        // Act
        _modelState.AddIdentityErrors(errors);

        // Assert: the "" key is what the form's error alert shows
        MessagesFor(string.Empty).Should().Equal("Optimistic concurrency failure, object has been modified.");
        _modelState.Keys.ToArray().Should().Equal(string.Empty);
    }

    [Fact]
    public void AddIdentityErrors_NoErrors_AddsNothing()
    {
        // Act
        _modelState.AddIdentityErrors([]);

        // Assert
        _modelState.Count.Should().Be(0);
        _modelState.ErrorCount.Should().Be(0);
    }

    [Fact]
    public void AddIdentityErrors_NullModelState_Throws()
    {
        // Arrange
        ModelStateDictionary modelState = null!;

        // Act
        var act = () => modelState.AddIdentityErrors([]);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void AddIdentityErrors_NullErrors_Throws()
    {
        // Act
        var act = () => _modelState.AddIdentityErrors(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    #endregion

    #region Helper Methods

    private static IdentityError Error(string code, string description) =>
        new() { Code = code, Description = description };

    private IEnumerable<string> MessagesFor(string key) =>
        _modelState[key]?.Errors.Select(error => error.ErrorMessage) ?? Enumerable.Empty<string>();

    #endregion
}
