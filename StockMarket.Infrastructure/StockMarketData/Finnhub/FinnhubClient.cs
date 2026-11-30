using StockMarket.Application.Common.Exceptions;

namespace StockMarket.Infrastructure.StockMarketData.Finnhub;

public sealed class FinnhubClient
{
    public const string ProviderName = "Finnhub";

    private readonly HttpClient _httpClient;

    public FinnhubClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    /// <exception cref="MarketDataUnavailableException">
    /// Network failure, timeout, non-success status, or a body that couldn't be read.
    /// </exception>
    public Task<T?> GetAsync<T>(string relativePath, CancellationToken cancellationToken = default)
    {
        return MarketDataHttp.GetJsonAsync<T>(_httpClient, ProviderName, relativePath, cancellationToken);
    }
}
