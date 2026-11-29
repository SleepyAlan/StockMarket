using Microsoft.AspNetCore.Mvc;

namespace StockMarket.Web.Models.Errors;

public sealed record ErrorViewModel(int StatusCode, string Title, string Message, string? RequestId)
{
    public bool ShowRequestId => StatusCode >= 500 && !string.IsNullOrWhiteSpace(RequestId);

    public static ErrorViewModel For(int statusCode, string? requestId)
    {
        var (title, message) = statusCode switch
        {
            StatusCodes.Status400BadRequest =>
                ("Bad request", "The request couldn't be processed. Check the address or the form and try again."),
            StatusCodes.Status403Forbidden =>
                ("Access denied", "You don't have permission to view this page."),
            StatusCodes.Status404NotFound =>
                ("Page not found", "This page doesn't exist or has moved."),
            StatusCodes.Status503ServiceUnavailable =>
                ("Temporarily unavailable", "A service this page depends on isn't responding. Try again in a minute."),
            >= 500 =>
                ("Something went wrong", "An unexpected error occurred on our side. If it keeps happening, include the reference below when you report it."),
            _ =>
                ("Something went wrong", "The request couldn't be completed.")
        };

        return new ErrorViewModel(statusCode, title, message, requestId);
    }
}