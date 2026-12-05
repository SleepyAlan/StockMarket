using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace StockMarket.Web.Extensions;

public static class IdentityErrorExtensions
{
    public static void AddIdentityErrors(this ModelStateDictionary modelState, IEnumerable<IdentityError> errors)
    {
        throw new NotImplementedException();
    }
}

