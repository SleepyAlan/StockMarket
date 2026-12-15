using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Portfolios;

namespace StockMarket.Application.Features.Portfolios.GetPortfolios;

/// <summary>Reads the signed-in user's portfolios for the portfolios page.</summary>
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

    /// <summary>The user's portfolios, A to Z by name (ignoring case); an empty list when there are none.</summary>
    /// <exception cref="UnauthorizedAccessException">
    /// No user is signed in. <c>[Authorize]</c> on the controller keeps this from happening; this check is the
    /// backstop.
    /// </exception>
    public async Task<IReadOnlyList<PortfolioSummary>> HandleAsync(
        GetPortfoliosQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query, nameof(query));
        var userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("User must be authenticated.");
        return await _portfolioQueries.GetByUserIdAsync(userId, cancellationToken);
    }
}
