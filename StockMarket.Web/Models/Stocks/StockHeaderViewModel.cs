namespace StockMarket.Web.Models.Stocks;

/// <summary>
/// The top of a stock's page, shared with its future sub-pages: who the listing is (logo or initial, name and
/// identifiers) and the watchlist control.
/// </summary>
/// <remarks>
/// <see cref="Watchlists"/> picks the control's state: null when nobody is signed in (nothing was read), so it offers
/// to log in; empty for a user with no watchlists, so it offers to create one; otherwise the user's watchlists for the
/// Add menu, in the query's order. It's <c>required</c> although it may be null, so whatever builds a header, a
/// sub-page included, has to say which. <see cref="InWatchlistsText"/> labels the button once any of them holds the
/// stock.
/// </remarks>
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
    public string? InWatchlistsText => WatchlistsThatContainsStockCount switch
    {
        0 => null,
        1 => "In 1 watchlist",
        _ => $"In {WatchlistsThatContainsStockCount} watchlists"
    };
    public int WatchlistsThatContainsStockCount => Watchlists?.Count(x => x.ContainsStock) ?? 0;
}
