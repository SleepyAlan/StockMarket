using Microsoft.EntityFrameworkCore;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Portfolios;

namespace StockMarket.Infrastructure.Persistence.Queries;

public sealed class PortfolioQueries : IPortfolioQueries
{
    private readonly ApplicationDbContext _dbContext;

    public PortfolioQueries(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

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
}
