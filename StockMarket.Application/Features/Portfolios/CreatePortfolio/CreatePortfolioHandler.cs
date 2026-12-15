using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Features.Portfolios.CreatePortfolio;

/// <summary>
/// Creates a portfolio for the signed-in user, after checking they don't already have one with that name.
/// </summary>
/// <remarks>
/// Every new portfolio is in US dollars, because every supported exchange trades in them.
/// </remarks>
public sealed class CreatePortfolioHandler
{
    private readonly IPortfolioRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUser;
    private readonly TimeProvider _timeProvider;

    private static readonly CurrencyCode UsdCurrencyCode = new("USD");

    public CreatePortfolioHandler(
        IPortfolioRepository repository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _timeProvider = timeProvider;
    }

    /// <summary>Creates the portfolio, dated by the injected <see cref="TimeProvider"/>, and saves it.</summary>
    /// <remarks>
    /// The portfolio is built first, so the name is validated and trimmed before anything else, and the duplicate
    /// check looks for the trimmed name: what would be stored. The check is only for a friendly error: two requests
    /// at the same moment can both pass it, and then the unique index on (UserId, Name) rejects the second save.
    /// </remarks>
    /// <returns>The new portfolio's id.</returns>
    /// <exception cref="ArgumentException">
    /// The name is blank, or longer than <see cref="Portfolio.NameMaxLength"/> after trimming.
    /// </exception>
    /// <exception cref="DuplicatePortfolioNameException">The user already has a portfolio with this name.</exception>
    /// <exception cref="UnauthorizedAccessException">No user is signed in.</exception>
    public async Task<Guid> HandleAsync(CreatePortfolioCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command, nameof(command));
        var userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("User must be authenticated.");

        var portfolio = new Portfolio(userId, command.Name, UsdCurrencyCode, _timeProvider.GetUtcNow());

        var portfolioExists = await _repository
            .PortfolioExistsByNameAsync(userId, portfolio.Name, cancellationToken);
        if (portfolioExists)
        {
            throw new DuplicatePortfolioNameException(portfolio.Name);
        }

        await _repository.AddAsync(portfolio, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return portfolio.PortfolioId;
    }
}
