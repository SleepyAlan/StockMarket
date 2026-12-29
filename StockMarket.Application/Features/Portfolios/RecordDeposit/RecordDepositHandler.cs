using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Features.Portfolios.RecordDeposit;

public sealed class RecordDepositHandler
{
    private readonly IPortfolioRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUser;
    private readonly TimeProvider _timeProvider;

    public RecordDepositHandler(
        IPortfolioRepository repository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser,
        TimeProvider timeProvider)
    {
        _currentUser = currentUser;
        _repository = repository;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    public async Task<Money> HandleAsync(
        RecordDepositCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        Guid userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("User must be authenticated.");

        var portfolio = await _repository
            .GetPortfolioByIdAsync(command.PortfolioId, cancellationToken);

        if (portfolio is null || portfolio.UserId != userId)
        {
            throw new PortfolioNotFoundException(command.PortfolioId);
        }

        var deposit = new Money(command.Amount, portfolio.Currency);

        portfolio.RecordDeposit(deposit, command.Date, _timeProvider.GetUtcNow());

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return deposit;
    }
}
