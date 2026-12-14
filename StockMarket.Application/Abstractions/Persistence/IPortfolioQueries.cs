using StockMarket.Application.Common.Models.Portfolios;

namespace StockMarket.Application.Abstractions.Persistence;

public interface IPortfolioQueries
{
    Task<IReadOnlyList<PortfolioSummary>> GetByUserIdAsync(
        Guid userId, CancellationToken cancellationToken = default);
}
