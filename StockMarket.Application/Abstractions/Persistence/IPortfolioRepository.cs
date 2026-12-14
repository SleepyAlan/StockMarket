using StockMarket.Domain.Entities;

namespace StockMarket.Application.Abstractions.Persistence;

public interface IPortfolioRepository
{
    Task<bool> PortfolioExistsByNameAsync(
        Guid userId, string name, CancellationToken cancellationToken = default);

    Task AddAsync(
        Portfolio portfolio, CancellationToken cancellationToken = default);
}
