using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockMarket.Domain.Entities;
using StockMarket.Infrastructure.Persistence;
using System.Net;
using System.Text.RegularExpressions;

namespace StockMarket.IntegrationTests.Helpers;

/// <summary>
/// Steps and page readers for the portfolio tests: the create form, the rows of the portfolios list, a portfolio's own
/// page with its transactions, and its deposit form. The general ones (a signed-in browser, reading a page, a
/// redirect's path, the text of some HTML) are in <see cref="WatchlistPages"/>.
/// </summary>
/// <remarks>Test classes import it with <c>using static</c>, as they do <see cref="WatchlistPages"/>.</remarks>
public static class PortfolioPages
{
    /// <summary>The portfolios page: the list and its create form.</summary>
    public const string PortfoliosUrl = "/portfolios";

    /// <summary>A portfolio's own page.</summary>
    public static string PortfolioUrl(Guid id) => $"{PortfoliosUrl}/{id}";

    /// <summary>A portfolio's deposit form, which posts back to its own URL.</summary>
    public static string DepositUrl(Guid id) => $"{PortfolioUrl(id)}/deposit";

    /// <summary>
    /// One row of the portfolios list: its link to the portfolio's page, the name, and the date after "Created", such
    /// as "Dec 10, 2026".
    /// </summary>
    public sealed record PortfolioRow(string Href, string Name, string CreatedOn);

    /// <summary>
    /// One row of a portfolio's transactions table, as its cells read: "Dec 1, 2026", "Deposit" and "$1,500.00".
    /// </summary>
    public sealed record TransactionRow(string Date, string Type, string Amount);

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
    /// Creates a portfolio through the form and returns its id, read from the redirect to its page. The "created" alert
    /// is still waiting, so it shows on the next page the browser reads.
    /// </summary>
    public static async Task<Guid> CreatePortfolioAndGetIdAsync(HttpClient browser, string name)
    {
        var response = await CreatePortfolioAsync(browser, name);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, $"creating \"{name}\" should succeed");
        return Guid.Parse(WatchlistPages.PathAndQuery(response)[$"{PortfoliosUrl}/".Length..]);
    }

    /// <summary>A browser signed in as a new account, with one empty portfolio made through its form.</summary>
    public static async Task<(HttpClient Browser, Guid Id)> SignedInWithPortfolioAsync(
        this WebApplicationFactory<Program> factory, string name = "Retirement")
    {
        var browser = await factory.SignedInBrowserAsync();
        return (browser, await CreatePortfolioAndGetIdAsync(browser, name));
    }

    /// <summary>The deposit form's two fields, as typed. A date box posts yyyy-MM-dd.</summary>
    public static Dictionary<string, string?> DepositFields(string amount, string date) => new()
    {
        ["Deposit.Amount"] = amount,
        ["Deposit.Date"] = date
    };

    /// <summary>Submits a portfolio's deposit form.</summary>
    public static Task<HttpResponseMessage> RecordDepositAsync(
        HttpClient browser, Guid portfolioId, string amount, string date) =>
        browser.SubmitAsync(DepositUrl(portfolioId), DepositUrl(portfolioId), DepositFields(amount, date));

    /// <summary>
    /// A portfolio's transactions in the order they were recorded, from the app's database: what was stored, which a
    /// page only shows formatted.
    /// </summary>
    public static async Task<List<PortfolioTransaction>> StoredTransactionsAsync(
        this WebApplicationFactory<Program> factory, Guid portfolioId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.PortfolioTransactions
            .AsNoTracking()
            .Where(transaction => transaction.PortfolioId == portfolioId)
            .OrderBy(transaction => transaction.Sequence)
            .ToListAsync();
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

    /// <summary>
    /// The rows of the transactions table on a portfolio's page, in page order; none when the page has no table.
    /// </summary>
    public static List<TransactionRow> TransactionRows(string page) =>
        Regex.Matches(TransactionsTable(page), "<tr\\b[^>]*>(.*?)</tr>", RegexOptions.Singleline)
            .Select(row => CellTexts(row.Groups[1].Value, "td"))
            .Where(cells => cells.Count > 0) // the header row has only th cells
            .Select(cells => new TransactionRow(cells[0], cells[1], cells[2]))
            .ToList();

    /// <summary>The transactions table's column headers, left to right; none when the page has no table.</summary>
    public static List<string> TransactionColumns(string page) => CellTexts(TransactionsTable(page), "th");

    /// <summary>The page's h1 as text: on a portfolio's page, its name.</summary>
    public static string HeadingText(string page) =>
        WatchlistPages.TextOf(Regex.Match(page, "<h1[^>]*>(.*?)</h1>", RegexOptions.Singleline).Groups[1].Value);

    /// <summary>
    /// The paragraph right after the h1, as text: the created date and currency on a portfolio's page, "To" and the
    /// portfolio's name on its deposit form.
    /// </summary>
    public static string LineUnderHeading(string page) =>
        WatchlistPages.TextOf(
            Regex.Match(page, "</h1>\\s*<p[^>]*>(.*?)</p>", RegexOptions.Singleline).Groups[1].Value);

    /// <summary>The inside of the table that the "Transactions" heading labels, or empty.</summary>
    private static string TransactionsTable(string page) =>
        Regex.Match(
            page,
            "<table\\b[^>]*aria-labelledby=\"transactions-heading\"[^>]*>(.*?)</table>",
            RegexOptions.Singleline).Groups[1].Value;

    /// <summary>The text of each <paramref name="tag"/> cell, "th" or "td", in page order.</summary>
    private static List<string> CellTexts(string html, string tag) =>
        Regex.Matches(html, $"<{tag}\\b[^>]*>(.*?)</{tag}>", RegexOptions.Singleline)
            .Select(cell => WatchlistPages.TextOf(cell.Groups[1].Value))
            .ToList();
}
