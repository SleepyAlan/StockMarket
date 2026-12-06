using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using StockMarket.Web.Models.Account;

namespace StockMarket.Web.Extensions;

/// <summary>
/// Shows ASP.NET Core Identity's errors on the registration form, each next to the field that caused it.
/// </summary>
public static class IdentityErrorExtensions
{
    /// <summary>
    /// Adds <paramref name="errors"/> to <paramref name="modelState"/> under the key of the field they belong to.
    /// </summary>
    /// <remarks>
    /// Matches on <see cref="IdentityError.Code"/>, never on the description, which is display text an
    /// <see cref="IdentityErrorDescriber"/> can reword or translate.
    /// <list type="bullet">
    /// <item>A taken or invalid user name or email: our own message on Email (Identity's says "Username").</item>
    /// <item>A password code: Identity's description on Password, because it states the configured rule.</item>
    /// <item>Anything else: Identity's description as a form-level error (key "").</item>
    /// </list>
    /// Each message is added once per field, even when two codes map to it: with unique emails required, a taken
    /// address reports both DuplicateUserName and DuplicateEmail.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="modelState"/> or <paramref name="errors"/> is null.
    /// </exception>
    public static void AddIdentityErrors(this ModelStateDictionary modelState, IEnumerable<IdentityError> errors)
    {
        ArgumentNullException.ThrowIfNull(modelState);
        ArgumentNullException.ThrowIfNull(errors);

        // Use a HashSet to avoid adding duplicate errors for the same field.
        var errorsSet = new HashSet<(string Key, string Message)>();

        foreach (var error in errors)
        {
            var (key, message) = GetKeyAndErrorMessage(error);
            if (errorsSet.Add((key, message)))
            {
                modelState.AddModelError(key, message);
            }
        }
    }

    /// <summary>
    /// The ModelState key and message for one error. Identity names each code after the
    /// <see cref="IdentityErrorDescriber"/> method that creates it, so <c>nameof</c> keeps these cases in step
    /// with Identity at compile time.
    /// </summary>
    private static (string Key, string Message) GetKeyAndErrorMessage(IdentityError error) => error.Code switch
    {
        nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.DuplicateEmail) =>
            (nameof(RegisterInput.Email), "An account with this email already exists."),

        nameof(IdentityErrorDescriber.InvalidUserName) or nameof(IdentityErrorDescriber.InvalidEmail) =>
            (nameof(RegisterInput.Email), "Enter a valid email address."),

        var code when code.StartsWith("Password", StringComparison.OrdinalIgnoreCase) =>
            (nameof(RegisterInput.Password), error.Description),

        _ => ("", error.Description)
    };
}
