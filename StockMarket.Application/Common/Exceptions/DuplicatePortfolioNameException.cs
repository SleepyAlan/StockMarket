namespace StockMarket.Application.Common.Exceptions;

/// <summary>
/// The user already has a portfolio with this name. Thrown by <c>CreatePortfolioHandler</c> before anything is
/// saved; the portfolios page catches it and shows its own message under the name field.
/// </summary>
/// <remarks>
/// A type of its own, so callers catch exactly this case. EF Core throws <see cref="InvalidOperationException"/>
/// when it's misused, so catching that instead would report such a bug as a taken name.
/// </remarks>
public sealed class DuplicatePortfolioNameException : Exception
{
    public string Name { get; }

    /// <summary>Creates the exception for a name the user already has.</summary>
    /// <param name="name">The name that's taken, trimmed as the portfolio would have stored it.</param>
    public DuplicatePortfolioNameException(string name)
        : base($"A portfolio with the name '{name}' already exists.")
    {
        Name = name;
    }
}
