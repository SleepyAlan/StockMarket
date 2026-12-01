namespace StockMarket.Application.Common.Models.MarketData;

/// <param name="WebsiteUrl">An absolute http or https URL, or null. Providers drop anything else, so a view can put it in an href.</param>
/// <param name="LogoUrl">An absolute https URL for the company logo, or null.</param>
/// <param name="IpoDate">The date the company listed, when the provider knows it.</param>
public sealed record CompanyProfileResult(
    StockReference Stock,
    string Name,
    string? CountryCode,
    string? Industry,
    string? Sector,
    string? Description,
    string? WebsiteUrl,
    string? LogoUrl = null,
    DateOnly? IpoDate = null);