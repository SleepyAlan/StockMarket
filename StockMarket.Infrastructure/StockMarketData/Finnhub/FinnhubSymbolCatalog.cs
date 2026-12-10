using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.StockMarketData.Finnhub.DTOs;
using System.Diagnostics.CodeAnalysis;
namespace StockMarket.Infrastructure.StockMarketData.Finnhub;

/// <summary>
/// Finnhub's list of securities on each supported exchange, kept in memory and refreshed by the first lookup after
/// <see cref="ListLifetime"/>. Lookups are dictionary reads, so verifying search hits costs no API calls once the
/// lists are loaded.
/// </summary>
/// <remarks>
/// <para>
/// Lookups that need the same list share one download. After Finnhub refuses a download, lookups for that exchange
/// don't call it again until the refusal's window ends (Finnhub's Retry-After, else <see cref="FailureWindow"/>).
/// Meanwhile an earlier list keeps answering; without one, those lookups fail straight away.
/// </para>
/// <para>
/// A singleton, so the lists outlive requests. Each download gets its <see cref="FinnhubClient"/> from a new DI
/// scope, because a singleton mustn't hold a typed HttpClient.
/// </para>
/// </remarks>
public sealed class FinnhubSymbolCatalog
{
    // Finnhub groups every US venue under exchange=US and narrows it with mic=.
    private const string FinnhubUsExchange = "US";
    /// <summary>How long a downloaded list answers before the next lookup downloads it again.</summary>
    public static readonly TimeSpan ListLifetime = TimeSpan.FromHours(6);
    /// <summary>How long a refusal blocks new downloads when Finnhub doesn't send Retry-After.</summary>
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(1);
    private readonly Lock _lock = new();
    private readonly Dictionary<string, ExchangeState> _states = new(StringComparer.OrdinalIgnoreCase);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<FinnhubSymbolCatalog> _logger;

    public FinnhubSymbolCatalog(
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<FinnhubSymbolCatalog> logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>The verified listing for <paramref name="symbol"/> on <paramref name="exchange"/>, or null.</summary>
    /// <exception cref="MarketDataUnavailableException">
    /// The exchange's list couldn't be downloaded and there's no earlier list to answer from. During the failure
    /// window it's thrown without calling Finnhub, with <see cref="MarketDataUnavailableException.RetryAfter"/> set to
    /// the time left.
    /// </exception>
    public async Task<VerifiedStockListing?> FindAsync(
        ExchangeCode exchange, TickerSymbol symbol, CancellationToken cancellationToken = default)
    {
        var index = await GetIndexAsync(exchange, cancellationToken);
        return index.GetValueOrDefault(symbol.Value);
    }

    /// <summary>
    /// The exchange's list: from memory while it's younger than <see cref="ListLifetime"/>, otherwise from a download
    /// shared with every caller waiting for the same list. During a failure window nothing is downloaded: the earlier
    /// list answers, or a new <see cref="MarketDataUnavailableException"/> is thrown when there isn't one.
    /// </summary>
    /// <remarks>
    /// The caller's token only ends that caller's wait; the shared download carries on for the others.
    /// </remarks>
    private async Task<IReadOnlyDictionary<string, VerifiedStockListing>> GetIndexAsync(
        ExchangeCode exchange, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        Task<IReadOnlyDictionary<string, VerifiedStockListing>>? download = null;
        lock (_lock)
        {
            ExchangeState state = GetExchangeState(exchange);

            if (state.List is not null && state.LoadedAt is not null &&
                now - state.LoadedAt < ListLifetime)
            {
                return state.List;
            }

            if (state.Failure is not null && state.FailedUntil is not null &&
                now < state.FailedUntil)
            {
                if (state.List is not null)
                {
                    return state.List;
                }
                throw new MarketDataUnavailableException(
                    state.Failure.Provider,
                    state.Failure.Reason,
                    $"Finnhub symbol list for {exchange.Value} is unavailable.")
                {
                    RetryAfter = state.FailedUntil - now
                };
            }

            state.Download ??= Task.Run(() => DownloadAsync(exchange));
            download = state.Download;
        }

        return await download.WaitAsync(cancellationToken);
    }

    /// <summary>Loads every supported exchange's list, one exchange at a time.</summary>
    /// <returns>How many exchanges have a list afterwards.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    /// <remarks>A refused exchange is remembered like any other refusal and doesn't stop the rest.</remarks>
    public async Task<int> WarmUpAsync(CancellationToken cancellationToken = default)
    {
        int loaded = 0;
        foreach (var exchange in SupportedExchanges.All)
        {
            try
            {
                await GetIndexAsync(exchange, cancellationToken);
                loaded += 1;
            }
            catch (MarketDataUnavailableException)
            {
                // Failure is already remembered in the exchange state.
            }
        }
        return loaded;
    }

    /// <summary>
    /// Downloads and indexes one exchange's list, and records the outcome for later lookups. A refusal is remembered
    /// until its window ends, and an earlier list, when there is one, is returned instead of the exception. Other
    /// failures aren't remembered.
    /// </summary>
    /// <remarks>One run is shared by every caller waiting for this list, so it takes no caller's token.</remarks>
    private async Task<IReadOnlyDictionary<string, VerifiedStockListing>> DownloadAsync(
        ExchangeCode exchange)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var client = scope.ServiceProvider.GetRequiredService<FinnhubClient>();

            string path =
                $"stock/symbol?exchange={FinnhubUsExchange}" +
                $"&mic={Uri.EscapeDataString(exchange.Value)}";

            var symbols = await client
                .GetAsync<List<FinnhubStockSymbolDto>>(path, CancellationToken.None)
                ?? throw new MarketDataUnavailableException(
                    FinnhubClient.ProviderName,
                    MarketDataFailureReason.Unavailable,
                    $"Finnhub returned no symbol list for {exchange.Value}.");

            var index = BuildIndex(exchange, symbols);
            lock (_lock)
            {
                ExchangeState state = GetExchangeState(exchange);
                state.List = index;
                state.LoadedAt = _timeProvider.GetUtcNow();
                state.Failure = null;
                state.Download = null;
            }
            return index;
        }
        catch (MarketDataUnavailableException ex)
        {
            IReadOnlyDictionary<string, VerifiedStockListing>? list = null;
            DateTimeOffset? loadedAt = null;
            lock (_lock)
            {
                ExchangeState state = GetExchangeState(exchange);
                state.Failure = ex;
                state.FailedUntil = _timeProvider.GetUtcNow() + (ex.RetryAfter ?? FailureWindow);
                state.Download = null;
                list = state.List;
                loadedAt = state.LoadedAt;
            }
            if (list is not null)
            {
                _logger.LogWarning(ex,
                    "Failed to download Finnhub symbol list for {Exchange}, but returning the old list loaded at {LoadedAt}.",
                    exchange.Value, loadedAt);
                return list;
            }
            throw;
        }
        catch
        {
            lock (_lock)
            {
                ExchangeState state = GetExchangeState(exchange);
                state.Download = null;
            }
            throw;
        }
    }

    /// <summary>
    /// The state for <paramref name="exchange"/>, created on first use. Call only while holding the lock.
    /// </summary>
    private ExchangeState GetExchangeState(ExchangeCode exchange)
    {

        var state = _states.TryGetValue(exchange.Value, out var existing) ? existing : null;
        if (state is null)
        {
            state = new ExchangeState();
            _states[exchange.Value] = state;
        }
        return state;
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

    /// <summary>
    /// What the catalogue knows about one exchange: its list, a download in progress, the last refusal.
    /// </summary>
    private sealed class ExchangeState
    {
        public IReadOnlyDictionary<string, VerifiedStockListing>? List { get; set; }
        public DateTimeOffset? LoadedAt { get; set; }
        public Task<IReadOnlyDictionary<string, VerifiedStockListing>>? Download { get; set; }
        public MarketDataUnavailableException? Failure { get; set; }
        public DateTimeOffset? FailedUntil { get; set; }
    }
}
