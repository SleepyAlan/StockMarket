using Microsoft.EntityFrameworkCore;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Portfolios;

namespace StockMarket.Infrastructure.Persistence.Queries;

/// <summary>
/// The EF Core implementation of <see cref="IPortfolioQueries"/>: projections read straight from the database.
/// </summary>
public sealed class PortfolioQueries : IPortfolioQueries
{
    private readonly ApplicationDbContext _dbContext;

    public PortfolioQueries(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Sorts before projecting: EF Core can't trace <c>PortfolioSummary.Name</c> back to a column through the
    /// record's constructor, so an OrderBy after the Select can't be translated to SQL.
    /// </remarks>
    public async Task<IReadOnlyList<PortfolioSummary>> GetByUserIdAsync(
        Guid userId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.Portfolios
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderBy(x => x.Name)
            .Select(x => new PortfolioSummary(x.PortfolioId, x.Name, x.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// One query: the owner and the id are filtered together, so someone else's portfolio finds no row, exactly like
    /// an id that doesn't exist. Nothing else is read, so there's no empty case to confuse with a missing one.
    /// </remarks>
    public async Task<PortfolioDetails?> GetDetailsAsync(
        Guid userId, Guid portfolioId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.Portfolios
            .AsNoTracking()
            .Where(x => x.UserId == userId && x.PortfolioId == portfolioId)
            .Select(x => new PortfolioDetails(
                x.PortfolioId,
                x.Name,
                x.Currency,
                x.CreatedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
