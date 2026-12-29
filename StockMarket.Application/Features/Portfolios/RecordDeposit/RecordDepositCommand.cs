namespace StockMarket.Application.Features.Portfolios.RecordDeposit;

public sealed record RecordDepositCommand(Guid PortfolioId, decimal Amount, DateOnly Date);
