using Microsoft.Extensions.Logging;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.StockMarketData.Finnhub.DTOs;


namespace StockMarket.Infrastructure.StockMarketData.Finnhub.Providers;

public sealed class FinnhubQuoteProvider : IQuoteProvider
{
    private readonly FinnhubClient _finnhubClient;
    private readonly ILogger<FinnhubQuoteProvider> _logger;

    public FinnhubQuoteProvider(FinnhubClient finnhubClient, ILogger<FinnhubQuoteProvider> logger)
    {
        _finnhubClient = finnhubClient;
        _logger = logger;
    }

    public async Task<StockQuote?> GetStockQuoteAsync(
        VerifiedStockListing listing, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(listing);

        var stock = listing.Stock;
        string relativePath = $"quote?symbol={Uri.EscapeDataString(stock.Symbol.Value)}";

        var response = await _finnhubClient.GetAsync<FinnhubQuoteResponse>(relativePath, cancellationToken);

        // Finnhub answers a symbol it doesn't know with zeros rather than an error.
        if (response?.Current is not > 0 ||
            response.Timestamp is null or <= 0)
        {
            _logger.LogWarning(
                "Finnhub returned no usable quote for {Stock}. Response: {@Response}",
                stock, response);
            return null;
        }

        // Finnhub's quote has no currency; the verified listing's trading currency is the right one.
        var currency = listing.Currency;

        return new StockQuote(
            Stock: stock,
            Price: new Money(response.Current.Value, currency),
            PreviousClose: response.PreviousClose is > 0
                ? new Money(response.PreviousClose.Value, currency)
                : null,
            AtThisTimeUtc: DateTimeOffset.FromUnixTimeSeconds(response.Timestamp.Value),
            Provider: FinnhubClient.ProviderName,
            Delay: MarketDataDelay.Unknown);
    }
}
