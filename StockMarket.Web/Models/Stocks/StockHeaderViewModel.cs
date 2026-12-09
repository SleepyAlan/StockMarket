namespace StockMarket.Web.Models.Stocks;

public sealed class StockHeaderViewModel
{
    public required string Symbol { get; init; }
    public required string Mic { get; init; }
    public required string ExchangeName { get; init; }
    public required string Currency { get; init; }
    public required string DisplayName { get; init; }
    public string? LogoUrl { get; init; }
    public required IReadOnlyList<WatchlistOptionViewModel>? Watchlists { get; init; }
    public string Initial =>
        DisplayName.FirstOrDefault(char.IsLetterOrDigit) is not default(char) and var s
            ? char.ToUpperInvariant(s).ToString() :
        Symbol.FirstOrDefault(char.IsLetterOrDigit) is not default(char) and var x
            ? char.ToUpperInvariant(x).ToString() : string.Empty;
    public string PageTitle => Symbol != DisplayName ? $"{DisplayName} ({Symbol})" : Symbol;
    public string? InWatchlistsText => Watchlists is null || WatchlistsCount == 0  ? null
        : WatchlistsCount == 1 ? $"In 1 watchlist"
        : $"In {WatchlistsCount} watchlists";
    public int WatchlistsCount => Watchlists?.Where(x => x.ContainsStock).Count() ?? 0;
}
