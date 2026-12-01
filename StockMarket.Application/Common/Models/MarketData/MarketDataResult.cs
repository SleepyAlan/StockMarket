using StockMarket.Application.Common.Exceptions;
using System.Diagnostics.CodeAnalysis;

namespace StockMarket.Application.Common.Models.MarketData;

/// <summary>
/// The outcome of one lookup on a page that combines several, so one failing provider call
/// doesn't take the others down with it. Missing and Failed stay separate because the page
/// says different things: "no profile for this fund" versus "try again in a minute".
/// </summary>
public sealed class MarketDataResult<T> where T : class
{
    private MarketDataResult(MarketDataStatus status, T? value, MarketDataUnavailableException? error)
    {
        Status = status;
        Value = value;
        Error = error;
    }

    public MarketDataStatus Status { get; }

    /// <summary>Set only when <see cref="Status"/> is <see cref="MarketDataStatus.Loaded"/>.</summary>
    public T? Value { get; }

    /// <summary>Set only when <see cref="Status"/> is <see cref="MarketDataStatus.Failed"/>, so the caller can log it.</summary>
    public MarketDataUnavailableException? Error { get; }

    [MemberNotNullWhen(true, nameof(Value))]
    public bool IsLoaded => Status == MarketDataStatus.Loaded;

    #region Factory methods
    public static MarketDataResult<T> Loaded(T value) =>
        new(MarketDataStatus.Loaded, value ?? throw new ArgumentNullException(nameof(value)), null);

    public static MarketDataResult<T> Missing() =>
        new(MarketDataStatus.Missing, null, null);

    public static MarketDataResult<T> Failed(MarketDataUnavailableException error) =>
        new(MarketDataStatus.Failed, null, error ?? throw new ArgumentNullException(nameof(error)));
    #endregion
}


public enum MarketDataStatus
{
    Loaded,  // the provider returned data
    Missing, // the provider answered, but has nothing for this listing
    Failed   // the provider couldn't answer: down, rate limited, or it rejected the key
}