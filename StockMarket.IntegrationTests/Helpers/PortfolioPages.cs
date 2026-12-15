using FluentAssertions;
using System.Net;
using System.Text.RegularExpressions;

namespace StockMarket.IntegrationTests.Helpers;

/// <summary>
/// Steps and page readers for the portfolio tests: the create form, the rows of the portfolios list, and a
/// portfolio's own page. The general ones (a signed-in browser, reading a page, a redirect's path, the text of some
/// HTML) are in <see cref="WatchlistPages"/>.
/// </summary>
/// <remarks>Test classes import it with <c>using static</c>, as they do <see cref="WatchlistPages"/>.</remarks>
public static class PortfolioPages
{
    /// <summary>The portfolios page: the list and its create form.</summary>
    public const string PortfoliosUrl = "/portfolios";

    /// <summary>A portfolio's own page.</summary>
    public static string PortfolioUrl(Guid id) => $"{PortfoliosUrl}/{id}";

    /// <summary>
    /// One row of the portfolios list: its link to the portfolio's page, the name, and the date after "Created", such
    /// as "Dec 10, 2026".
    /// </summary>
    public sealed record PortfolioRow(string Href, string Name, string CreatedOn);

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

    /// <summary>
    /// Creates a portfolio through the form and returns its id, read from the link on its row, as a visitor finds it.
    /// </summary>
    public static async Task<Guid> CreatePortfolioAndGetIdAsync(HttpClient browser, string name)
    {
        await CreatePortfolioAndExpectRedirectAsync(browser, name);
        var row = PortfolioRows(await ReadPortfoliosPageAsync(browser))
            .Single(candidate => candidate.Name == name.Trim());
        return Guid.Parse(row.Href[$"{PortfoliosUrl}/".Length..]);
    }

    /// <summary>The portfolios page, checked for a 200 and HTML-decoded.</summary>
    public static Task<string> ReadPortfoliosPageAsync(HttpClient browser) =>
        WatchlistPages.ReadOkPageAsync(browser, PortfoliosUrl);

    /// <summary>
    /// The rows of the portfolios list, in page order. Each row is one link (read by <see cref="WatchlistPages.Rows"/>)
    /// holding the name, then "Created" and the date; its text is split at the last " Created ", so a name containing
    /// the word still reads whole.
    /// </summary>
    public static List<PortfolioRow> PortfolioRows(string page) =>
        WatchlistPages.Rows(page)
            .Select(row =>
            {
                var text = Regex.Match(row.Text, "^(.*) Created (.*)$");
                return new PortfolioRow(row.Href, text.Groups[1].Value, text.Groups[2].Value);
            })
            .ToList();
}
