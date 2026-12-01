using Microsoft.Extensions.Logging;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Infrastructure.StockMarketData.Finnhub.DTOs;
using System.Globalization;

namespace StockMarket.Infrastructure.StockMarketData.Finnhub.Providers;

public sealed class FinnhubCompanyProfileProvider : ICompanyProfileProvider
{
    private readonly FinnhubClient _client;
    private readonly ILogger<FinnhubCompanyProfileProvider> _logger;

    public FinnhubCompanyProfileProvider(FinnhubClient client, ILogger<FinnhubCompanyProfileProvider> logger)
    {
        _client = client;
        _logger = logger;
    }

    public async Task<CompanyProfileResult?> GetCompanyProfileAsync(
        StockReference stockReference,
        CancellationToken cancellationToken = default)
    {
        var relativePath = $"stock/profile2?symbol={Uri.EscapeDataString(stockReference.Symbol.Value)}";

        var response = await _client.GetAsync<FinnhubCompanyProfileResponse>(relativePath, cancellationToken);

        // Finnhub returns {} for symbols it has no profile for
        if (response is null ||
            string.IsNullOrWhiteSpace(response.Name) ||
            !string.Equals(response.Ticker, stockReference.Symbol.Value, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation(
                "No company profile found for symbol: {Symbol}. Finnhub response: {@Response}",
                stockReference.Symbol.Value, response);
            return null;
        }

        return new CompanyProfileResult(
            Stock: stockReference,
            Name: response.Name.Trim(),
            CountryCode: NullIfBlank(response.Country),
            Industry: NullIfBlank(response.Industry),
            Sector: null,
            Description: null,
            WebsiteUrl: AbsoluteUrl(response.WebsiteUrl, allowHttp: true),
            LogoUrl: AbsoluteUrl(response.Logo, allowHttp: false),
            IpoDate: ParseDate(response.IpoDate));
    }

    #region Private Helpers

    private static string? NullIfBlank(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    // Logos must be https: an http image on an https page is mixed content.
    private static string? AbsoluteUrl(string? value, bool allowHttp)
    {
        return
            Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || (allowHttp && uri.Scheme == Uri.UriSchemeHttp))
                ? uri.AbsoluteUri
                : null;
    }

    private static DateOnly? ParseDate(string? value)
    {
        return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
    }

    #endregion
}
