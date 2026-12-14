using FluentAssertions;
using System.Net;
using System.Text.RegularExpressions;

namespace StockMarket.IntegrationTests.Helpers;

/// <summary>
/// Steps and page readers for the portfolio tests: the create form, and the rows of the portfolios list. The general
/// ones (a signed-in browser, reading a page, a redirect's path, the text of some HTML) are in
/// <see cref="WatchlistPages"/>.
/// </summary>
/// <remarks>Test classes import it with <c>using static</c>, as they do <see cref="WatchlistPages"/>.</remarks>
public static class PortfolioPages
{
    /// <summary>The portfolios page: the list and its create form.</summary>
    public const string PortfoliosUrl = "/portfolios";

    /// <summary>
    /// One row of the portfolios list: the name, and the date after "Created", such as "Dec 10, 2026".
    /// </summary>
    public sealed record PortfolioRow(string Name, string CreatedOn);

    /// <summary>The create form's one field.</summary>
    public static Dictionary<string, string?> PortfolioFields(string name) => new() { ["Name"] = name };

    /// <summary>Submits the create form with <paramref name="name"/>.</summary>
    public static Task<HttpResponseMessage> CreatePortfolioAsync(HttpClient browser, string name) =>
        browser.SubmitAsync(PortfoliosUrl, PortfoliosUrl, PortfolioFields(name));

    /// <summary>Submits the create form and checks that it redirected, as a successful create does.</summary>
    public static async Task CreatePortfolioAndExpectRedirectAsync(HttpClient browser, string name)
    {
        var response = await CreatePortfolioAsync(browser, name);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, $"creating \"{name}\" should succeed");
    }

    /// <summary>The portfolios page, checked for a 200 and HTML-decoded.</summary>
    public static Task<string> ReadPortfoliosPageAsync(HttpClient browser) =>
        WatchlistPages.ReadOkPageAsync(browser, PortfoliosUrl);

    /// <summary>
    /// The rows of the portfolios list, in page order. Each row is a list item holding the name, then "Created" and the
    /// date; its text is split at the last " Created ", so a name containing the word still reads whole.
    /// </summary>
    public static List<PortfolioRow> PortfolioRows(string page) =>
        Regex.Matches(page, "<li class=\"list-group-item[^\"]*\"[^>]*>(.*?)</li>", RegexOptions.Singleline)
            .Select(row => Regex.Match(WatchlistPages.TextOf(row.Groups[1].Value), "^(.*) Created (.*)$"))
            .Select(text => new PortfolioRow(text.Groups[1].Value, text.Groups[2].Value))
            .ToList();
}
