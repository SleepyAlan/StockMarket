using StockMarket.Domain.Entities;

namespace StockMarket.Application.Abstractions.Persistence;

/// <summary>
/// What changing portfolios needs from storage. Adds are saved by <see cref="IUnitOfWork"/>; pages read through
/// <see cref="IPortfolioQueries"/> instead.
/// </summary>
public interface IPortfolioRepository
{
    /// <summary>
    /// Whether <paramref name="userId"/> already has a portfolio called <paramref name="name"/> (trimmed, as
    /// stored), ignoring case as the unique index on (UserId, Name) does.
    /// </summary>
    Task<bool> PortfolioExistsByNameAsync(
        Guid userId, string name, CancellationToken cancellationToken = default);

    /// <summary>Adds a new portfolio, to be stored by the unit of work's next save.</summary>
    Task AddAsync(
        Portfolio portfolio, CancellationToken cancellationToken = default);

    Task<Portfolio?> GetPortfolioByIdAsync(
        Guid portfolioId, CancellationToken cancellationToken = default);
}
