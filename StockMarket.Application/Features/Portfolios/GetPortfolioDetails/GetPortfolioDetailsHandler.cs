using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Portfolios;

namespace StockMarket.Application.Features.Portfolios.GetPortfolioDetails;

/// <summary>
/// Reads one portfolio for its page, but only if it belongs to the signed-in user: the ownership rule for reads.
/// </summary>
/// <remarks>
/// The route only says which portfolio. Whose it must be always comes from <see cref="ICurrentUserService"/>, so
/// changing the id in the URL can't reach someone else's portfolio.
/// </remarks>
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

    /// <summary>The portfolio's details, or null when the user has no portfolio with that id.</summary>
    /// <returns>
    /// Null both when the portfolio doesn't exist and when it belongs to someone else. The controller answers 404 to
    /// both, so guessing ids reveals nothing.
    /// </returns>
    /// <exception cref="UnauthorizedAccessException">
    /// No user is signed in. <c>[Authorize]</c> on the controller keeps this from happening; this check is the
    /// backstop.
    /// </exception>
    public async Task<PortfolioDetails?> HandleAsync(
        GetPortfolioDetailsQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query, nameof(query));

        var userId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("User must be authenticated.");

        return await _portfolioQueries.GetDetailsAsync(userId, query.PortfolioId, cancellationToken);
    }
}
