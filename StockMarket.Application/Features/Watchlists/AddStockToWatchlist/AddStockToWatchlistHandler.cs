using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;

namespace StockMarket.Application.Features.Watchlists.AddStockToWatchlist;

/// <summary>Adds a stock listing that's already in the database to one of the signed-in user's watchlists.</summary>
public sealed class AddStockToWatchlistHandler
{
    private readonly IWatchlistRepository _repository;
    private readonly IStockListingReader _stockListingReader;
    private readonly ICurrentUserService _currentUser;
    private readonly IUnitOfWork _unitOfWork;

    public AddStockToWatchlistHandler(
        IWatchlistRepository repository,
        IStockListingReader stockListingReader,
        ICurrentUserService currentUser,
        IUnitOfWork unitOfWork)
    {
        _repository = repository;
        _stockListingReader = stockListingReader;
        _currentUser = currentUser;
        _unitOfWork = unitOfWork;
    }

    /// <summary>Adds the listing to the watchlist, then saves.</summary>
    /// <exception cref="UnauthorizedAccessException">No user is signed in.</exception>
    /// <exception cref="WatchlistNotFoundException">
    /// The watchlist doesn't exist or isn't the user's. The listing isn't checked then.
    /// </exception>
    /// <exception cref="StockListingNotFoundException">No listing has this id.</exception>
    /// <exception cref="StockMarket.Domain.Exceptions.StockAlreadyInWatchlistException">
    /// The listing is already in the watchlist; nothing is saved.
    /// </exception>
    public async Task HandleAsync(
        AddStockToWatchlistCommand command, 
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command, nameof(command));

        Guid userId = _currentUser.UserId ?? 
            throw new UnauthorizedAccessException("User must be authenticated.");

        var watchlist = await _repository
            .GetWatchlistByIdAsync(command.WatchlistId, cancellationToken);

        if (watchlist is null || watchlist.UserId != userId)
        {
            throw new WatchlistNotFoundException(command.WatchlistId);
        }

        var stockListingExists = await _stockListingReader
            .StockListingExistsByIdAsync(command.StockListingId, cancellationToken);
        if (!stockListingExists)
        {
            throw new StockListingNotFoundException(command.StockListingId);
        }

        watchlist.AddStock(command.StockListingId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
