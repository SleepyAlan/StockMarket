namespace StockMarket.Web.Models.Stocks;

/// <summary>
/// The price-history API's JSON body, which stock-chart.js reads. It's this app's contract, built from the provider's
/// series by <see cref="StockMarket.Web.Mapping.PriceHistoryMapper"/>, so Application types are never serialized directly.
/// </summary>
/// <param name="Currency">The ISO code the prices are in, e.g. "USD".</param>
/// <param name="Adjusted"><see langword="true"/> when the prices are adjusted for splits, dividends and spin-offs.</param>
/// <param name="Provider">Where the bars came from, e.g. "Alpaca"; the chart's footer note names it.</param>
/// <param name="Bars">One bar per trading day in strictly ascending order; empty when the range has no prices.</param>
public sealed record PriceHistoryResponse(
    string Currency, 
    bool Adjusted,
    string Provider,
    IReadOnlyList<PriceBarResponse> Bars);

/// <summary>One trading day. In JavaScript the prices become doubles: fine for drawing, never for money arithmetic.</summary>
/// <param name="Time">The New York trading date as "yyyy-MM-dd", which Lightweight Charts reads as a day.</param>
/// <param name="Open">The first trade's price.</param>
/// <param name="High">The day's highest price.</param>
/// <param name="Low">The day's lowest price.</param>
/// <param name="Close">The closing price, which the line chart plots.</param>
/// <param name="Volume">Shares traded that day.</param>
public sealed record PriceBarResponse(
    string Time, 
    decimal Open, 
    decimal High,
    decimal Low,
    decimal Close,
    long Volume);