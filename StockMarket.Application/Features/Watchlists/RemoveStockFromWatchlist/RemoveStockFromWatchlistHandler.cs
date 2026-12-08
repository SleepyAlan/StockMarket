using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;

namespace StockMarket.Application.Features.Watchlists.RemoveStockFromWatchlist;

/// <summary>Removes a stock from one of the signed-in user's watchlists.</summary>
public sealed class RemoveStockFromWatchlistHandler
{
    private readonly IWatchlistRepository _repository;
    private readonly ICurrentUserService _currentUser;
    private readonly IUnitOfWork _unitOfWork;

    public RemoveStockFromWatchlistHandler(
        IWatchlistRepository repository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork)
    {
        _repository = repository;
        _currentUser = currentUserService;
        _unitOfWork = unitOfWork;
    }

    /// <summary>Removes the listing from the watchlist, then saves.</summary>
    /// <exception cref="UnauthorizedAccessException">No user is signed in.</exception>
    /// <exception cref="WatchlistNotFoundException">
    /// The watchlist doesn't exist or isn't the user's. The all-zeros id gets this too: it matches nothing.
    /// </exception>
    /// <exception cref="StockMarket.Domain.Exceptions.StockNotInWatchlistException">
    /// The listing isn't in the watchlist; nothing is saved.
    /// </exception>
    public async Task HandleAsync(RemoveStockFromWatchlistCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command, nameof(command));

        Guid userId = _currentUser.UserId ??
            throw new UnauthorizedAccessException("User must be authenticated.");

        var watchlist = await _repository.GetWatchlistByIdAsync(command.WatchlistId, cancellationToken);

        if (watchlist is null || watchlist.UserId != userId)
        {
            throw new WatchlistNotFoundException(command.WatchlistId);
        }
            
        watchlist.RemoveStock(command.StockListingId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
