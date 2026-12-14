using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Features.Portfolios.CreatePortfolio;

public sealed class CreatePortfolioHandler
{
    private readonly IPortfolioRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUser;
    private readonly TimeProvider _timeProvider;

    // The currency code for USD, used as the default currency for new portfolios.
    private static readonly CurrencyCode UsdCurrencyCode =  new CurrencyCode("USD");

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
