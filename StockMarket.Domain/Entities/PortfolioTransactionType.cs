namespace StockMarket.Domain.Entities;

/// <summary>
/// What a <see cref="PortfolioTransaction"/> records. Other types arrive with the slices that need them.
/// </summary>
/// <remarks>
/// Stored by name, so renaming a member means migrating the rows that use it. Numbering starts at 1, so a type nobody
/// set (0) is never valid.
/// </remarks>
public enum PortfolioTransactionType
{
    /// <summary>Money paid into the portfolio.</summary>
    Deposit = 1,
}
