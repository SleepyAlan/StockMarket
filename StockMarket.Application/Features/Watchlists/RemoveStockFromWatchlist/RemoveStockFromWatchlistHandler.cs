using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;

namespace StockMarket.Application.Features.Watchlists.RemoveStockFromWatchlist;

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
