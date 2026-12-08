using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Domain.Entities;

namespace StockMarket.Application.Features.Watchlists.CreateWatchlist;

/// <summary>
/// Creates a watchlist for the signed-in user, after checking they don't already have one with that name.
/// </summary>
public sealed class CreateWatchlistHandler
{
    private readonly IWatchlistRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUser;

    public CreateWatchlistHandler(
        IWatchlistRepository repository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
    }

    /// <summary>Creates the watchlist and saves it.</summary>
    /// <remarks>
    /// The entity is built first, so the name is validated and trimmed before anything else, and the duplicate check
    /// looks for the trimmed name: what would be stored. SQL Server's default collation ignores case, so "tech"
    /// matches "Tech", as it does in the unique index on (UserId, Name). The check is only for a friendly error: two
    /// requests at the same moment can both pass it, and then the unique index rejects the second save.
    /// </remarks>
    /// <returns>The new watchlist's id.</returns>
    /// <exception cref="ArgumentException">
    /// The name is blank, or longer than <see cref="Watchlist.NameMaxLength"/> after trimming.
    /// </exception>
    /// <exception cref="DuplicateWatchlistNameException">The user already has a watchlist with this name.</exception>
    /// <exception cref="UnauthorizedAccessException">No user is signed in.</exception>
    public async Task<Guid> HandleAsync(
        CreateWatchlistCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command, nameof(command));

        Guid userId = _currentUser.UserId ??
            throw new UnauthorizedAccessException("User is not authenticated.");

        var watchlist = new Watchlist(userId, command.Name);

        bool exists = await _repository
            .WatchlistExistsByNameAsync(userId, watchlist.Name, cancellationToken);
        if (exists)
        {
            throw new DuplicateWatchlistNameException(watchlist.Name);
        }

        await _repository.AddAsync(watchlist, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return watchlist.WatchlistId;
    }
}
