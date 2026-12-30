namespace StockMarket.Web.Models.Portfolios;

/// <summary>
/// Everything the deposit page renders: the portfolio the deposit goes to, its currency code ("USD"), the dates the
/// date picker offers, and the form's input.
/// </summary>
/// <remarks>
/// The input is named <see cref="Deposit"/> because the form's fields then post as "Deposit.Amount" and
/// "Deposit.Date", which MVC binds to the POST action's <c>deposit</c> parameter: the prefix ignores case.
/// </remarks>
public sealed class RecordDepositViewModel
{
    public required Guid PortfolioId { get; init; }
    public required string PortfolioName { get; init; }
    public required string Currency { get; init; }
    /// <summary>The earliest date allowed, from the domain: Jan 1, 1900.</summary>
    public required DateOnly EarliestDate { get; init; }
    /// <summary>Today in New York: the latest date allowed, and the date picker's maximum.</summary>
    public required DateOnly LatestDate { get; init; }
    public required RecordDepositInput Deposit { get; init; }
}
