using Polly;
using StockMarket.Application.Common.Exceptions;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace StockMarket.Infrastructure.StockMarketData;

/// <summary>
/// GET-and-deserialize shared by the market-data clients. Every transport, status and parsing
/// failure becomes a <see cref="MarketDataUnavailableException"/>, so nothing above
/// Infrastructure sees HttpRequestException, Polly or System.Text.Json types.
/// </summary>
internal static class MarketDataHttp
{
    public static async Task<T?> GetJsonAsync<T>(
        HttpClient httpClient,
        string provider,
        string relativePath,
        CancellationToken cancellationToken)
    {
        // Query strings stay out of exception messages, and so out of the logs.
        string endpoint = relativePath.Split('?', 2)[0];

        try
        {
            using var response = await httpClient.GetAsync(
                relativePath,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw StatusFailure(provider, endpoint, response);
            }

            return await response.Content.ReadFromJsonAsync<T>(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // the caller gave up; not a provider failure
        }
        catch (Exception ex) when (ex is 
            HttpRequestException or IOException or JsonException
            or ExecutionRejectedException or OperationCanceledException)
        {
            // Network failure, dropped connection, unreadable body, resilience timeout or open
            // circuit (Polly's ExecutionRejectedException), or HttpClient's own timeout.
            throw new MarketDataUnavailableException(
                provider,
                MarketDataFailureReason.Unavailable,
                $"{provider} request to '{endpoint}' failed ({ex.GetType().Name}).",
                ex);
        }
    }

    private static MarketDataUnavailableException StatusFailure(
        string provider, string endpoint, HttpResponseMessage response)
    {
        var reason = response.StatusCode switch
        {
            HttpStatusCode.TooManyRequests => MarketDataFailureReason.RateLimited,
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => MarketDataFailureReason.AccessDenied,
            _ => MarketDataFailureReason.Unavailable
        };

        return new MarketDataUnavailableException(
            provider,
            reason,
            $"{provider} returned {(int)response.StatusCode} for '{endpoint}'.")
        {
            RetryAfter = GetRetryAfter(response)
        };
    }

    private static TimeSpan? GetRetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } => date > DateTimeOffset.UtcNow
                ? date - DateTimeOffset.UtcNow : TimeSpan.Zero,
            _ => null
        };
}
