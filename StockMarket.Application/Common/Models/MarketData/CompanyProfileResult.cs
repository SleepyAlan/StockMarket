
namespace StockMarket.Application.Common.Models.MarketData;

public sealed record CompanyProfileResult(
    StockReference Stock,
    string Name,
    string? CountryCode,
    string? Industry,
    string? Sector,
    string? Description,
    string? WebsiteUrl);
