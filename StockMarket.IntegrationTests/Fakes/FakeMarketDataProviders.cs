using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;

namespace StockMarket.IntegrationTests.Fakes;

/// <summary>In-memory company profiles: a listing has a profile only if the test set one.</summary>
public sealed class FakeCompanyProfileProvider : ICompanyProfileProvider
{
    private readonly Dictionary<StockReference, CompanyProfileResult> _profiles = [];

    /// <summary>When set, every lookup throws it, as if the provider were down.</summary>
    public Exception? Failure { get; set; }

    public void Set(CompanyProfileResult profile) => _profiles[profile.Stock] = profile;

    public void Clear()
    {
        _profiles.Clear();
        Failure = null;
    }

    public Task<CompanyProfileResult?> GetCompanyProfileAsync(
        StockReference stockReference, CancellationToken cancellationToken = default) =>
        Failure is not null
            ? Task.FromException<CompanyProfileResult?>(Failure)
            : Task.FromResult(_profiles.GetValueOrDefault(stockReference));
}

/// <summary>In-memory quotes: a listing has a price only if the test set one.</summary>
public sealed class FakeQuoteProvider : IQuoteProvider
{
    private readonly Dictionary<StockReference, StockQuote> _quotes = [];

    /// <summary>When set, every lookup throws it, as if the provider were down.</summary>
    public Exception? Failure { get; set; }

    public void Set(StockQuote quote) => _quotes[quote.Stock] = quote;

    public void Clear()
    {
        _quotes.Clear();
        Failure = null;
    }

    public Task<StockQuote?> GetStockQuoteAsync(
        VerifiedStockListing listing, CancellationToken cancellationToken = default) =>
        Failure is not null
            ? Task.FromException<StockQuote?>(Failure)
            : Task.FromResult(_quotes.GetValueOrDefault(listing.Stock));
}
