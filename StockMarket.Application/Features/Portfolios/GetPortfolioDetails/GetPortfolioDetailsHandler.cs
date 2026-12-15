using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Portfolios;

namespace StockMarket.Application.Features.Portfolios.GetPortfolioDetails;

public sealed class GetPortfolioDetailsHandler
{
    private readonly IPortfolioQueries _portfolioQueries;
    private readonly ICurrentUserService _currentUser;

    public GetPortfolioDetailsHandler(
        IPortfolioQueries portfolioQueries,
        ICurrentUserService currentUser)
    {
        _portfolioQueries = portfolioQueries;
        _currentUser = currentUser;
    }

    public async Task<PortfolioDetails?> HandleAsync(
        GetPortfolioDetailsQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query, nameof(query));

        var userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("User must be authenticated.");

        return await _portfolioQueries.GetDetailsAsync(userId, query.PortfolioId, cancellationToken);
    }
}
