using StockMarket.Application.Common.Models;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Web.Presentation;

/// <summary>
/// Display names for exchange MICs. People recognize "Nasdaq", not "XNAS"; the MIC stays in URLs and data.
/// </summary>
public static class ExchangeNames
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["XNAS"] = "Nasdaq",
        ["XNYS"] = "NYSE",
        ["ARCX"] = "NYSE Arca",
        ["BATS"] = "Cboe BZX",
        ["XASE"] = "NYSE American",
    };

    /// <summary>The display name, or the MIC itself when there isn't one.</summary>
    public static string For(ExchangeCode exchange) => For(exchange.Value);

    /// <inheritdoc cref="For(ExchangeCode)"/>
    public static string For(string mic) => Names.GetValueOrDefault(mic, mic);

    /// <summary>
    /// "Nasdaq, NYSE, NYSE Arca, Cboe BZX and NYSE American", built from
    /// <see cref="SupportedExchanges.All"/> so the page never advertises a market the backend rejects.
    /// </summary>
    public static string SupportedList { get; } =
        JoinAsSentence(SupportedExchanges.All.Select(exchange => For(exchange)).ToList());

    private static string JoinAsSentence(IReadOnlyList<string> items) => items.Count switch
    {
        0 => string.Empty,
        1 => items[0],
        _ => $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}"
    };
}
