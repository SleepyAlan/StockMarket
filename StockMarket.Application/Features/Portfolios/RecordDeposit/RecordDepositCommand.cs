namespace StockMarket.Application.Features.Portfolios.RecordDeposit;

/// <summary>Asks to record a deposit into one of the signed-in user's portfolios.</summary>
/// <remarks>
/// The amount is a plain number in the portfolio's currency, which the handler looks up. The date is the calendar
/// date the user entered.
/// </remarks>
public sealed record RecordDepositCommand(Guid PortfolioId, decimal Amount, DateOnly Date);
