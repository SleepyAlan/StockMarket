using StockMarket.Application.Common.Exceptions;

namespace StockMarket.Web.Models.Stocks;

/// <summary>Everything the search page renders. The view switches on <see cref="Status"/>.</summary>
public sealed class StockSearchViewModel
{
    public required StockSearchStatus Status { get; init; }

    // The search as typed, so the form shows it again.
    public string? Query { get; init; }

    public string? QueryError { get; init; }

    // Verified listings to show.
    public IReadOnlyList<StockSearchItemViewModel> Results { get; init; } = [];

    // Verified listings before the cap.
    public int TotalCount { get; init; }

    // Hits that couldn't be verified on a supported exchange. They get no row.
    public int UnsupportedCount { get; init; }

    public string? UnavailableMessage { get; init; }

    public string ResultsHeading =>
        TotalCount > Results.Count ? $"Showing {Results.Count} of {TotalCount} matches for “{Query}”"
        : Results.Count == 1 ? $"1 match for “{Query}”"
        : $"{Results.Count} matches for “{Query}”";

    public string? UnsupportedNote => UnsupportedCount switch
    {
        0 => null,
        1 => "1 match is listed on an exchange this app doesn't cover yet.",
        _ => $"{UnsupportedCount} matches are listed on exchanges this app doesn't cover yet."
    };

    #region Factory methods for the various states.

    public static StockSearchViewModel Landing() => new() { Status = StockSearchStatus.Landing };

    public static StockSearchViewModel Invalid(string? query, string error) => new()
    {
        Status = StockSearchStatus.Invalid,
        Query = query,
        QueryError = error
    };

    public static StockSearchViewModel Unavailable(string? query, MarketDataFailureReason reason) => new()
    {
        Status = StockSearchStatus.Unavailable,
        Query = query,
        UnavailableMessage = reason == MarketDataFailureReason.RateLimited
            ? "Search is busy right now. Wait a minute and try again."
            : "Search is temporarily unavailable because the market-data provider isn't responding. Try again in a minute."
    };

    #endregion
}

/// <summary>
/// Represents the outcome state of a stock search operation.
/// </summary>
public enum StockSearchStatus
{
    Landing,     // no search yet
    Invalid,     // the query failed validation; nothing was searched
    Results,     // at least one verified listing
    NoResults,   // searched, nothing verified
    Unavailable  // the market-data provider couldn't answer
}