using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.Persistence;
using StockMarket.IntegrationTests.Fixtures;
using System.Net;
using System.Text.RegularExpressions;

namespace StockMarket.IntegrationTests.Helpers;

/// <summary>
/// Steps and page readers shared by the watchlist page tests: a signed-in browser, a watchlist made through its form,
/// stocks seeded straight into the database or listed in the fake catalogue, and the rows the pages render.
/// </summary>
/// <remarks>
/// Test classes import it with <c>using static</c>, so the steps and readers read like local helpers. The steps that
/// need the app's services or its market-data fakes are extension methods on the factory.
/// </remarks>
public static class WatchlistPages
{
    /// <summary>The watchlists page: the list and its create form.</summary>
    public const string WatchlistsUrl = "/watchlists";

    /// <summary>A stock that <see cref="AddStocksAsync"/> put in a watchlist: its listing's id and when it was added.</summary>
    public sealed record SeededStock(Guid StockListingId, DateTimeOffset AddedAtUtc);

    /// <summary>A browser signed in as a new account. Registering signs the account in.</summary>
    public static async Task<HttpClient> SignedInBrowserAsync(this WebApplicationFactory<Program> factory)
    {
        var browser = factory.CreateBrowser();
        var response = await browser.RegisterAsync(AccountSession.NewEmail());
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, "registering signs the new account in");
        return browser;
    }

    /// <summary>Submits the create form with <paramref name="name"/>.</summary>
    public static Task<HttpResponseMessage> CreateWatchlistAsync(HttpClient browser, string name) =>
        browser.SubmitAsync(WatchlistsUrl, WatchlistsUrl, Fields(name));

    /// <summary>Submits the create form and checks that it redirected, as a successful create does.</summary>
    public static async Task CreateAndExpectRedirectAsync(HttpClient browser, string name)
    {
        var response = await CreateWatchlistAsync(browser, name);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, $"creating \"{name}\" should succeed");
    }

    /// <summary>Creates a watchlist through the form and reads its id from the list's link to it.</summary>
    public static async Task<Guid> CreateWatchlistAndGetIdAsync(HttpClient browser, string name)
    {
        await CreateAndExpectRedirectAsync(browser, name);
        var link = Rows(await ReadWatchlistsPageAsync(browser))
            .Single(candidate => candidate.Text.StartsWith(name + " ", StringComparison.Ordinal))
            .Href;
        return Guid.Parse(link["/watchlists/".Length..]);
    }

    /// <summary>The create form's one field.</summary>
    public static Dictionary<string, string?> Fields(string name) => new() { ["Name"] = name };

    /// <summary>The watchlists page, checked for a 200 and HTML-decoded.</summary>
    public static Task<string> ReadWatchlistsPageAsync(HttpClient browser) => ReadOkPageAsync(browser, WatchlistsUrl);

    /// <summary>The page at <paramref name="url"/>, checked for a 200 and HTML-decoded.</summary>
    public static async Task<string> ReadOkPageAsync(HttpClient browser, string url)
    {
        var response = await browser.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadPageAsync();
    }

    /// <summary>
    /// The redirect's path and query. The login challenge's Location is absolute; the app's own redirects are relative.
    /// </summary>
    public static string PathAndQuery(HttpResponseMessage response)
    {
        var location = response.Headers.Location!;
        return location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
    }

    /// <summary>
    /// The rows on the watchlists page, each one a link: its href, and its text with tags removed and spaces collapsed,
    /// such as "Dividend stocks No stocks".
    /// </summary>
    public static List<(string Href, string Text)> Rows(string page) =>
        Regex.Matches(page, "<a class=\"list-group-item[^\"]*\"([^>]*)>(.*?)</a>", RegexOptions.Singleline)
            .Select(row => (
                Href: Regex.Match(row.Groups[1].Value, "href=\"([^\"]*)\"").Groups[1].Value,
                Text: TextOf(row.Groups[2].Value)))
            .ToList();

    /// <summary>
    /// The stock rows on a watchlist's page: each row's link to its stock page, and the link's text with tags removed
    /// and spaces collapsed, such as "AAPL Apple Inc. Added Nov 28, 2026 Nasdaq".
    /// </summary>
    /// <remarks>
    /// Found by the link's href, /stocks/{mic}/{symbol}, which no other link on the page has. The row itself isn't the
    /// link, because its Remove button can't sit inside one.
    /// </remarks>
    public static List<(string Href, string Text)> StockRows(string page) =>
        Regex.Matches(page, "<a [^>]*href=\"(/stocks/[^/\"]+/[^\"]+)\"[^>]*>(.*?)</a>", RegexOptions.Singleline)
            .Select(row => (Href: row.Groups[1].Value, Text: TextOf(row.Groups[2].Value)))
            .ToList();

    /// <summary>The text of an HTML fragment: tags replaced by spaces, then runs of white space collapsed.</summary>
    public static string TextOf(string html) =>
        Regex.Replace(Regex.Replace(html, "<[^>]*>", " "), @"\s+", " ").Trim();

    /// <summary>
    /// Puts stocks in a watchlist straight through the app's database, for pages that need a watchlist with stocks.
    /// Each gets its own company and listing. Returns each stock's listing id and when it was added, by symbol.
    /// </summary>
    public static async Task<Dictionary<string, SeededStock>> AddStocksAsync(
        this WebApplicationFactory<Program> factory,
        Guid watchlistId,
        params (string Symbol, string Mic, string CompanyName)[] stocks)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var watchlist = await db.Watchlists.Include(w => w.Items).SingleAsync(w => w.WatchlistId == watchlistId);

        var added = new Dictionary<string, SeededStock>();
        foreach (var (symbol, mic, companyName) in stocks)
        {
            var company = new Company(companyName, "US");
            var listing = new StockListing(
                company.CompanyId, new TickerSymbol(symbol), new ExchangeCode(mic), new CurrencyCode("USD"));
            db.Companies.Add(company);
            db.StockListings.Add(listing);
            watchlist.AddStock(listing.StockListingId);
            var item = watchlist.Items.Single(candidate => candidate.StockListingId == listing.StockListingId);
            added[symbol] = new SeededStock(listing.StockListingId, item.AddedAtUtc);
        }

        await db.SaveChangesAsync();
        return added;
    }

    /// <summary>
    /// Lists a stock in the fake catalogue with a company profile, so the first add of it can register it, as the real
    /// providers allow. Returns the stock's page, such as /stocks/XNAS/AAPL.
    /// </summary>
    public static string ListInCatalogue(
        this StockMarketWebFactory factory, string symbol, string mic, string companyName)
    {
        var listing = factory.Listings.Add(symbol, new ExchangeCode(mic), name: companyName.ToUpperInvariant());
        factory.Profiles.Set(new CompanyProfileResult(
            listing.Stock, companyName, CountryCode: "US", Industry: null, Sector: null, Description: null,
            WebsiteUrl: null));
        return StockUrl(symbol, mic);
    }

    /// <summary>A stock's page: /stocks/{mic}/{symbol}.</summary>
    public static string StockUrl(string symbol, string mic) => $"/stocks/{mic}/{symbol}";

    /// <summary>
    /// Whether the app's database has a listing for this symbol and exchange, that is, whether an add registered it.
    /// </summary>
    public static async Task<bool> IsRegisteredAsync(
        this WebApplicationFactory<Program> factory, string symbol, string mic)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ticker = new TickerSymbol(symbol);
        var exchange = new ExchangeCode(mic);
        return await db.StockListings
            .AnyAsync(listing => listing.Symbol == ticker && listing.Exchange == exchange);
    }

    /// <summary>
    /// Six characters that make a made-up ticker unique: every test shares one database, and listings are unique per
    /// exchange and symbol.
    /// </summary>
    public static string UniqueSuffix() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    /// <summary>Every market-data fake fails. <c>ResetFakes</c>, called by each test class's constructor, clears it.</summary>
    public static void FailAllMarketData(this StockMarketWebFactory factory)
    {
        var down = new MarketDataUnavailableException("Fake", MarketDataFailureReason.Unavailable, "Provider is down.");
        factory.Search.Failure = down;
        factory.Listings.Failure = down;
        factory.Profiles.Failure = down;
        factory.Quotes.Failure = down;
        factory.History.Failure = down;
    }
}
