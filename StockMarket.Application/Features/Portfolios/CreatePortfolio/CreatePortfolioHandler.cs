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

        if (_currentUser.UserId is null)
        {
            throw new UnauthorizedAccessException("User must be authenticated.");
        }
        var userId = _currentUser.UserId.Value;
        var portfolio = new Portfolio(userId, command.Name, new CurrencyCode("USD"), _timeProvider.GetUtcNow());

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
