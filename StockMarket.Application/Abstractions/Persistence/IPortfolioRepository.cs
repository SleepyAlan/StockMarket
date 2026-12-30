using StockMarket.Domain.Entities;

namespace StockMarket.Application.Abstractions.Persistence;

/// <summary>
/// What changing portfolios needs from storage. Adds and changes are saved by <see cref="IUnitOfWork"/>; pages read
/// through <see cref="IPortfolioQueries"/> instead.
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

    /// <summary>
    /// The portfolio with all its transactions, tracked, so what's recorded on it is stored by the unit of work's next
    /// save; null when no portfolio has this id.
    /// </summary>
    /// <remarks>
    /// No owner check: any user's portfolio comes back. Callers compare <see cref="Portfolio.UserId"/> with the
    /// signed-in user before changing anything, and answer as if it didn't exist when it isn't theirs.
    /// </remarks>
    Task<Portfolio?> GetPortfolioByIdAsync(
        Guid portfolioId, CancellationToken cancellationToken = default);
}
