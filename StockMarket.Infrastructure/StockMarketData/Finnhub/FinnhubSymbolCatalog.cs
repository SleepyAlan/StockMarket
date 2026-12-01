using Microsoft.Extensions.Caching.Memory;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.StockMarketData.Finnhub.DTOs;
using System.Diagnostics.CodeAnalysis;

namespace StockMarket.Infrastructure.StockMarketData.Finnhub;

/// <summary>
/// Finnhub's list of securities on each supported exchange, fetched once per exchange and kept in
/// memory for six hours. Lookups are dictionary reads, so verifying search hits costs no API
/// calls once the lists are loaded.
/// </summary>
public sealed class FinnhubSymbolCatalog
{
    // Finnhub groups every US venue under exchange=US and narrows it with mic=.
    private const string FinnhubUsExchange = "US";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(6);

    private readonly FinnhubClient _client;
    private readonly IMemoryCache _cache;

    public FinnhubSymbolCatalog(FinnhubClient client, IMemoryCache cache)
    {
        _client = client;
        _cache = cache;
    }

    /// <summary>The verified listing for <paramref name="symbol"/> on <paramref name="exchange"/>, or null.</summary>
    /// <exception cref="MarketDataUnavailableException">The exchange's list couldn't be loaded.</exception>
    public async Task<VerifiedStockListing?> FindAsync(
        ExchangeCode exchange, TickerSymbol symbol, CancellationToken cancellationToken = default)
    {
        var index = await GetIndexAsync(exchange, cancellationToken);
        return index.GetValueOrDefault(symbol.Value);
    }

    private async Task<IReadOnlyDictionary<string, VerifiedStockListing>> GetIndexAsync(
        ExchangeCode exchange, CancellationToken cancellationToken)
    {
        string cacheKey = $"finnhub:symbols:{exchange.Value}";

        if (_cache.TryGetValue(cacheKey, out IReadOnlyDictionary<string, VerifiedStockListing>? cached) &&
            cached is not null)
        {
            return cached;
        }

        string path =
            $"stock/symbol?exchange={FinnhubUsExchange}" +
            $"&mic={Uri.EscapeDataString(exchange.Value)}";

        var symbols = await _client
            .GetAsync<List<FinnhubStockSymbolDto>>(path, cancellationToken)
            ?? throw new MarketDataUnavailableException(
                FinnhubClient.ProviderName,
                MarketDataFailureReason.Unavailable,
                $"Finnhub returned no symbol list for {exchange.Value}.");

        var index = BuildIndex(exchange, symbols);
        _cache.Set(cacheKey, index, CacheDuration);
        return index;
    }

    /// <summary>
    /// Keeps only entries that can be verified without guessing: listed on this exchange, with a
    /// currency, a display symbol equal to the trading symbol, and a symbol that appears once.
    /// </summary>
    private static IReadOnlyDictionary<string, VerifiedStockListing> BuildIndex(
        ExchangeCode exchange, IEnumerable<FinnhubStockSymbolDto> symbols)
    {
        // A null value marks a symbol seen more than once: ambiguous, so excluded at the end.
        var candidates = new Dictionary<string, VerifiedStockListing?>(StringComparer.OrdinalIgnoreCase);

        foreach (var dto in symbols)
        {
            if (!string.Equals(dto.Mic, exchange.Value, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(dto.Symbol) ||
                string.IsNullOrWhiteSpace(dto.Currency))
            {
                continue;
            }

            // A different display symbol means the listing needs provider-specific symbol mapping.
            if (!string.IsNullOrWhiteSpace(dto.DisplaySymbol) &&
                !string.Equals(dto.DisplaySymbol, dto.Symbol, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!TryCreateListing(exchange, dto.Symbol, dto.Currency, dto.Description, out var listing))
            {
                continue;
            }

            string key = listing.Stock.Symbol.Value;
            candidates[key] = candidates.ContainsKey(key) ? null : listing; // null = ambiguous
        }

        return candidates
            .Where(pair => pair.Value is not null)
            .ToDictionary(pair => pair.Key, pair => pair.Value!, StringComparer.OrdinalIgnoreCase);
    }

    private static bool TryCreateListing(
        ExchangeCode exchange,
        string symbol,
        string currency,
        string? description,
        [NotNullWhen(true)] out VerifiedStockListing? listing)
    {
        try
        {
            var ticker = new TickerSymbol(symbol);

            listing = new VerifiedStockListing(
                Stock: new StockReference(ticker, exchange),
                Currency: new CurrencyCode(currency),
                ProviderSymbol: ticker.Value,
                Provider: FinnhubClient.ProviderName,
                Name: string.IsNullOrWhiteSpace(description) ? null : description.Trim());

            return true;
        }
        catch (ArgumentException)
        {
            // Rejected TickerSymbol or a malformed currency code.
            listing = null;
            return false;
        }
    }
}
