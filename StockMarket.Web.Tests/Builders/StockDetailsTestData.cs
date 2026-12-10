using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Features.Stocks.GetStockDetails;
using StockMarket.Domain.ValueObjects;
using System.Globalization;

namespace StockMarket.Web.Tests.Builders;

/// <summary>
/// Market data for the details-page tests. The defaults describe Apple on Nasdaq with everything loaded;
/// pass arguments only for the part a test is about.
/// </summary>
internal static class StockDetailsTestData
{
    public const string AppleLogoUrl = "https://static2.finnhub.io/file/publicdatany/finnhubimage/stock_logo/AAPL.png";

    public static readonly CurrencyCode Usd = new("USD");

    /// <summary>18:00 UTC on Nov 28, 2026, which is 1:00 PM in New York (EST).</summary>
    public static readonly DateTimeOffset QuoteTime = new(2026, 11, 28, 18, 0, 0, TimeSpan.Zero);

    public static StockReference Stock(string symbol = "AAPL", string mic = "XNAS") =>
        new(new TickerSymbol(symbol), new ExchangeCode(mic));

    /// <param name="name">The catalogue's name for the listing, used when there's no profile.</param>
    public static VerifiedStockListing Listing(string symbol = "AAPL", string mic = "XNAS", string? name = "APPLE INC") =>
        new(Stock(symbol, mic), Usd, ProviderSymbol: symbol, Provider: "Finnhub", Name: name);

    /// <summary>
    /// A listing as the app stored it when someone first added it: the app's own catalogue as the provider, and the
    /// company's stored name.
    /// </summary>
    public static VerifiedStockListing StoredListing(
        string symbol = "AAPL", string mic = "XNAS", string name = "Apple Inc") =>
        new(Stock(symbol, mic), Usd, ProviderSymbol: symbol, Provider: VerifiedStockListing.AppCatalogue, Name: name);

    public static CompanyProfileResult Profile(
        string name = "Apple Inc",
        string? countryCode = "US",
        string? industry = "Technology",
        string? websiteUrl = "https://www.apple.com/",
        string? logoUrl = AppleLogoUrl,
        string? ipoDate = "1980-12-12",
        string symbol = "AAPL",
        string mic = "XNAS") =>
        new(
            Stock(symbol, mic),
            name,
            countryCode,
            industry,
            Sector: null,
            Description: null,
            websiteUrl,
            logoUrl,
            ipoDate is null ? null : DateOnly.ParseExact(ipoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture));

    public static StockQuote Quote(
        decimal price = 278.85m,
        decimal? previousClose = 275.73m,
        string symbol = "AAPL",
        string mic = "XNAS") =>
        new(
            Stock(symbol, mic),
            new Money(price, Usd),
            previousClose is { } close ? new Money(close, Usd) : null,
            QuoteTime,
            Provider: "Finnhub",
            MarketDataDelay.Unknown);

    public static MarketDataUnavailableException Failure(
        MarketDataFailureReason reason = MarketDataFailureReason.Unavailable) =>
        new("Finnhub", reason, $"Finnhub failed: {reason}.");

    public static MarketDataResult<T> Loaded<T>(T value) where T : class =>
        MarketDataResult<T>.Loaded(value);

    /// <summary>A Missing or Failed result, for tests about a section that didn't load.</summary>
    public static MarketDataResult<T> NotLoaded<T>(MarketDataStatus status) where T : class => status switch
    {
        MarketDataStatus.Missing => MarketDataResult<T>.Missing(),
        MarketDataStatus.Failed => MarketDataResult<T>.Failed(Failure()),
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Use Loaded(...) for loaded data.")
    };

    public static StockDetailsResult Result(
        VerifiedStockListing? listing = null,
        MarketDataResult<CompanyProfileResult>? profile = null,
        MarketDataResult<StockQuote>? quote = null) =>
        new(
            listing ?? Listing(),
            profile ?? Loaded(Profile()),
            quote ?? Loaded(Quote()),
            CatalogueError: null);
}
