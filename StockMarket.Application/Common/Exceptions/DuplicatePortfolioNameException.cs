namespace StockMarket.Application.Common.Exceptions;

public sealed class DuplicatePortfolioNameException : Exception
{
    public string Name { get; }

    public DuplicatePortfolioNameException(string name)
        : base($"A portfolio with the name '{name}' already exists.")
    {
        Name = name;
    }
}
