using System.Net;
using System.Text.RegularExpressions;

namespace StockMarket.IntegrationTests.Helpers;

/// <summary>
/// Reads pages and submits their forms the way a browser does: GET the page, take the antiforgery token from its
/// HTML, then POST the fields with it. The client's cookie handler sends the matching antiforgery cookie.
/// </summary>
public static partial class HtmlForms
{
    /// <summary>The hidden field the form tag helper adds to every POST form.</summary>
    public const string TokenField = "__RequestVerificationToken";

    /// <summary>
    /// The response body with HTML entities decoded, so text Razor encoded (an apostrophe becomes
    /// <c>&amp;#x27;</c>) compares as it was written.
    /// </summary>
    public static async Task<string> ReadPageAsync(this HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    /// <summary>
    /// GETs <paramref name="pageUrl"/>, then POSTs <paramref name="fields"/> with that page's antiforgery token to
    /// <paramref name="actionUrl"/>. Null fields are left out; empty strings are sent as empty fields.
    /// </summary>
    public static async Task<HttpResponseMessage> SubmitAsync(
        this HttpClient client,
        string pageUrl,
        string actionUrl,
        IReadOnlyDictionary<string, string?> fields)
    {
        var page = await client.GetAsync(pageUrl);
        page.EnsureSuccessStatusCode(); // a redirect here means the page never rendered its form

        var token = ReadAntiforgeryToken(await page.Content.ReadAsStringAsync());
        return await client.PostAsync(actionUrl, Encode(fields, token));
    }

    /// <summary>POSTs <paramref name="fields"/> without an antiforgery token, as a form on another site would.</summary>
    public static Task<HttpResponseMessage> PostWithoutTokenAsync(
        this HttpClient client,
        string actionUrl,
        IReadOnlyDictionary<string, string?> fields) =>
        client.PostAsync(actionUrl, Encode(fields, token: null));

    /// <summary>The value of the first antiforgery field in <paramref name="html"/>.</summary>
    public static string ReadAntiforgeryToken(string html)
    {
        var input = AntiforgeryInput().Match(html);
        if (!input.Success)
        {
            throw new InvalidOperationException($"The page has no {TokenField} field. Does it render a POST form?");
        }

        return WebUtility.HtmlDecode(ValueAttribute().Match(input.Value).Groups[1].Value);
    }

    /// <summary>
    /// The error shown for <paramref name="field"/>: the text of its validation message span (asp-validation-for),
    /// empty when the field is valid, or null when the page has no such span.
    /// </summary>
    /// <remarks>
    /// Check this rather than the whole page: the input tag helper also writes every message the field could show
    /// into its data-val-* attributes, so a page-wide Contain passes whether or not the error is displayed.
    /// </remarks>
    public static string? FieldError(string html, string field)
    {
        var span = Regex.Match(
            html,
            $"<span[^>]*data-valmsg-for=\"{Regex.Escape(field)}\"[^>]*>(.*?)</span>",
            RegexOptions.Singleline);

        return span.Success ? span.Groups[1].Value.Trim() : null;
    }

    private static FormUrlEncodedContent Encode(IReadOnlyDictionary<string, string?> fields, string? token)
    {
        var pairs = fields
            .Where(field => field.Value is not null)
            .Select(field => new KeyValuePair<string, string>(field.Key, field.Value!))
            .ToList();

        if (token is not null)
        {
            pairs.Add(new KeyValuePair<string, string>(TokenField, token));
        }

        return new FormUrlEncodedContent(pairs);
    }

    [GeneratedRegex("<input[^>]*name=\"__RequestVerificationToken\"[^>]*>")]
    private static partial Regex AntiforgeryInput();

    [GeneratedRegex("value=\"([^\"]*)\"")]
    private static partial Regex ValueAttribute();
}
