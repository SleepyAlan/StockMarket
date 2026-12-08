using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;

namespace StockMarket.Application.Features.Watchlists.AddStockToWatchlist;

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
