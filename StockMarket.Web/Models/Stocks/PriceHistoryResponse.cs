namespace StockMarket.Web.Models.Stocks;

/// <summary>
/// JSON DTO stock-chart.js reads, which represents historical price data returned by a market data provider.
/// </summary>
public sealed record PriceHistoryResponse(
    string Currency, 
    bool Adjusted,
    string Provider,
    IReadOnlyList<PriceBarResponse> Bars);

public sealed record PriceBarResponse(
    string Time, 
    decimal Open, 
    decimal High,
    decimal Low,
    decimal Close,
    long Volume);