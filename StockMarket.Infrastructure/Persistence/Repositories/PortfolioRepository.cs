using Microsoft.EntityFrameworkCore;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Domain.Entities;

namespace StockMarket.Infrastructure.Persistence.Repositories;

/// <summary>The EF Core implementation of <see cref="IPortfolioRepository"/>.</summary>
public sealed class PortfolioRepository : IPortfolioRepository
{
    private readonly ApplicationDbContext _dbContext;

    public PortfolioRepository(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }
    /// <inheritdoc/>
    public async Task AddAsync(Portfolio portfolio, CancellationToken cancellationToken = default)
    {
        await _dbContext.Portfolios.AddAsync(portfolio, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Portfolio?> GetPortfolioByIdAsync(Guid portfolioId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.Portfolios
            .Include(x => x.Transactions)
            .SingleOrDefaultAsync(x => x.PortfolioId == portfolioId, cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>Runs in SQL Server, so the comparison follows the column's collation.</remarks>
    public async Task<bool> PortfolioExistsByNameAsync(Guid userId, string name, CancellationToken cancellationToken = default)
    {
        return await _dbContext.Portfolios
            .AnyAsync(x => x.UserId == userId && x.Name == name, cancellationToken);
    }
}
