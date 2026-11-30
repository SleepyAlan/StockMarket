using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Common.Models;

public sealed class SupportedExchanges
{
    public static readonly ExchangeCode Nasdaq = new("XNAS");
    public static readonly ExchangeCode Nyse = new("XNYS");
    public static readonly ExchangeCode NyseArca = new("ARCX");
    public static readonly ExchangeCode CboeBzx = new("BATS");
    public static readonly ExchangeCode NyseAmerican = new("XASE");

    public static IReadOnlyList<ExchangeCode> All { get; } =
        [
            Nasdaq,
            Nyse,
            NyseArca,
            CboeBzx,
            NyseAmerican
        ];

    public static bool IsSupported(ExchangeCode exchange) => All.Contains(exchange);
}
