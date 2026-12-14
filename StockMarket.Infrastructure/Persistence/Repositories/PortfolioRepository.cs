using Microsoft.EntityFrameworkCore;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Domain.Entities;

namespace StockMarket.Infrastructure.Persistence.Repositories;

public sealed class PortfolioRepository : IPortfolioRepository
{
    private readonly ApplicationDbContext _dbContext;

    public PortfolioRepository(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }
    public async Task AddAsync(Portfolio portfolio, CancellationToken cancellationToken = default)
    {
        await _dbContext.Portfolios.AddAsync(portfolio, cancellationToken);
    }

    public async Task<bool> PortfolioExistsByNameAsync(Guid userId, string name, CancellationToken cancellationToken = default)
    {
        return await _dbContext.Portfolios
            .AnyAsync(x => x.UserId == userId && x.Name == name, cancellationToken);
    }
}
