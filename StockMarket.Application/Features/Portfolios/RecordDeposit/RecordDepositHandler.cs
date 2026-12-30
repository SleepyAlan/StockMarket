using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Features.Portfolios.RecordDeposit;

/// <summary>
/// Records a deposit into one of the signed-in user's portfolios, in the portfolio's currency, and saves it.
/// </summary>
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

    /// <summary>
    /// Checks that the portfolio is the user's, records the deposit, then saves once. The time of recording, and with
    /// it today in New York for the date check, comes from the injected <see cref="TimeProvider"/>.
    /// </summary>
    /// <remarks>
    /// Ownership comes first, so someone else's portfolio is never changed. Two deposits saved at the same moment can
    /// take the same sequence number; the unique index then refuses the second save (an error page, for now).
    /// </remarks>
    /// <returns>The amount recorded, in the portfolio's currency, for the confirmation message.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is null.</exception>
    /// <exception cref="UnauthorizedAccessException">No user is signed in; nothing is read.</exception>
    /// <exception cref="PortfolioNotFoundException">
    /// The portfolio doesn't exist or isn't the user's; nothing is saved.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The amount is zero or less or over the limit (<see cref="ArgumentOutOfRangeException"/>), or has a fraction of
    /// a cent; nothing is saved.
    /// </exception>
    /// <exception cref="StockMarket.Domain.Exceptions.TransactionDateOutOfRangeException">
    /// The date is before Jan 1, 1900 or after today in New York; nothing is saved.
    /// </exception>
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
