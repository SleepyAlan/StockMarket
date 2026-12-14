using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Portfolios;

namespace StockMarket.Application.Features.Portfolios.GetPortfolios;

public sealed class GetPortfoliosHandler
{
    private readonly IPortfolioQueries _portfolioQueries;
    private readonly ICurrentUserService _currentUser;

    public GetPortfoliosHandler(
        IPortfolioQueries portfolioQueries,
        ICurrentUserService currentUser)
    {
        _portfolioQueries = portfolioQueries;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<PortfolioSummary>> HandleAsync(
        GetPortfoliosQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query, nameof(query));
        if (_currentUser.UserId is null)
        {
            throw new UnauthorizedAccessException("User must be authenticated.");
        }
        var userId = _currentUser.UserId.Value;
        return await _portfolioQueries.GetByUserIdAsync(userId, cancellationToken);
    }
}
