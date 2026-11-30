using StockMarket.Application.Common.Exceptions;

namespace StockMarket.Infrastructure.StockMarketData.Alpaca;

public sealed class AlpacaClient
{
    public const string ProviderName = "Alpaca";

    private readonly HttpClient _httpClient;

    public AlpacaClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    /// <exception cref="MarketDataUnavailableException">
    /// Network failure, timeout, non-success status, or a body that couldn't be read.
    /// </exception>
    public Task<T?> GetAsync<T>(string relativePath, CancellationToken cancellationToken = default) =>
        MarketDataHttp.GetJsonAsync<T>(_httpClient, ProviderName, relativePath, cancellationToken);
}
