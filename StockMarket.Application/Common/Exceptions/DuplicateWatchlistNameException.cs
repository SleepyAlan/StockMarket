namespace StockMarket.Application.Common.Exceptions;

public sealed class DuplicateWatchlistNameException : Exception
{
    public string Name { get; }
    public DuplicateWatchlistNameException(string name)
        : base($"A watchlist with the name '{name}' already exists.")
    {
        Name = name;
    }
}
