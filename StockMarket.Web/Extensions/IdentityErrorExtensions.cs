using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using StockMarket.Web.Models.Account;

namespace StockMarket.Web.Extensions;

public static class IdentityErrorExtensions
{
    public static void AddIdentityErrors(this ModelStateDictionary modelState, IEnumerable<IdentityError> errors)
    {
        ArgumentNullException.ThrowIfNull(modelState);
        ArgumentNullException.ThrowIfNull(errors);

        // Use a HashSet to avoid adding duplicate errors for the same field.
        var errorsSet = new HashSet<(string, string)>();

        foreach (var error in errors)
        {
            var (key, message) = GetKeyAndErrorMessage(error);
            if (errorsSet.Add((key, message)))
            {
                modelState.AddModelError(key, message);
            }
        }
    }

    private static (string, string) GetKeyAndErrorMessage(IdentityError error) => error.Code switch
    {
        nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.DuplicateEmail) => 
            (nameof(RegisterInput.Email), "An account with this email already exists."),

        nameof(IdentityErrorDescriber.InvalidUserName) or nameof(IdentityErrorDescriber.InvalidEmail) =>
            (nameof(RegisterInput.Email), "Enter a valid email address."),

        var code when code.StartsWith("Password") =>
            (nameof(RegisterInput.Password), error.Description),

        _ => ("", error.Description)
    };
}

