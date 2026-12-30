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
    /// Two queries, and the first guards the second. It filters by the owner and the id together, so someone else's
    /// portfolio finds no row, exactly like an id that doesn't exist, and null is returned before anything else is
    /// read. That's why the second can filter by the portfolio's id alone. It also keeps a portfolio without
    /// transactions, which gets an empty list, apart from a missing one. Both sort keys descend, so of two
    /// transactions on the same day, the one recorded last comes first.
    /// </remarks>
    public async Task<PortfolioDetails?> GetDetailsAsync(
        Guid userId, Guid portfolioId, CancellationToken cancellationToken = default)
    {
        var portfolio = await _dbContext.Portfolios
            .AsNoTracking()
            .Where(x => x.UserId == userId && x.PortfolioId == portfolioId)
            .Select(x => new { x.PortfolioId, x.Name, x.Currency, x.CreatedAtUtc })
            .SingleOrDefaultAsync(cancellationToken);

        if (portfolio is null)
        {
            return null;
        }

        var transactions = await _dbContext.PortfolioTransactions
            .AsNoTracking()
            .Where(x => x.PortfolioId == portfolioId)
            .OrderByDescending(x => x.Date)
            .ThenByDescending(x => x.Sequence)
            .Select(x => new PortfolioTransactionSummary(x.Date, x.Type, x.Amount))
            .ToListAsync(cancellationToken);

        return new PortfolioDetails(
            portfolio.PortfolioId,
            portfolio.Name,
            portfolio.Currency,
            portfolio.CreatedAtUtc,
            transactions);
    }
}
