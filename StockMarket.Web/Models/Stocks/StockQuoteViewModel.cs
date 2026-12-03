using StockMarket.Web.Presentation;

namespace StockMarket.Web.Models.Stocks;

public sealed class StockQuoteViewModel
{
    public required string PriceText { get; init; }  // "$278.85"
    public required string Currency { get; init; }   // "USD"
    public PriceChange? Change { get; init; }        // null without a usable previous close
    public required string AsOfText { get; init; }   // "Nov 28, 1:00 PM ET"
    public required string Provider { get; init; }   // "Finnhub"
}
