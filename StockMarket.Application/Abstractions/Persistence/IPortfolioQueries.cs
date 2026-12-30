using StockMarket.Application.Common.Models.Portfolios;

namespace StockMarket.Application.Abstractions.Persistence;

/// <summary>
/// Read-only questions about portfolios, answered straight from the database for display. Changes go through
/// <see cref="IPortfolioRepository"/> and the <c>Portfolio</c> entity instead.
/// </summary>
public interface IPortfolioQueries
{
    /// <summary>The user's portfolios, A to Z by name (ignoring case).</summary>
    /// <param name="userId">The owner: the signed-in user, never a value taken from the request.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>Only that user's portfolios; an empty list when there are none.</returns>
    Task<IReadOnlyList<PortfolioSummary>> GetByUserIdAsync(
        Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// One portfolio with its transactions, if it belongs to <paramref name="userId"/>. A portfolio that doesn't exist
    /// and one that belongs to someone else get the same answer, null, so callers can't tell them apart.
    /// </summary>
    /// <param name="userId">
    /// Whose portfolio it must be: the signed-in user, never a value taken from the request.
    /// </param>
    /// <param name="portfolioId">Which portfolio, usually from the URL.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <returns>
    /// The portfolio, or null. Its transactions are sorted newest first, by date and then by sequence, both descending;
    /// the list is empty when there are none.
    /// </returns>
    Task<PortfolioDetails?> GetDetailsAsync(
        Guid userId, Guid portfolioId, CancellationToken cancellationToken = default);
}
