using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Features.Stocks.ResolveOrRegisterStockListing;

namespace StockMarket.Application.Features.Watchlists.AddStockToWatchlist;

/// <summary>
/// Adds a stock to one of the signed-in user's watchlists, registering its listing first if nobody has added it before.
/// </summary>
public sealed class AddStockToWatchlistHandler
{
    private readonly IWatchlistRepository _repository;
    private readonly ResolveOrRegisterStockListingHandler _resolveOrRegister;
    private readonly ICurrentUserService _currentUser;
    private readonly IUnitOfWork _unitOfWork;

    public AddStockToWatchlistHandler(
        IWatchlistRepository repository,
        ResolveOrRegisterStockListingHandler resolveOrRegister,
        ICurrentUserService currentUser,
        IUnitOfWork unitOfWork)
    {
        _repository = repository;
        _resolveOrRegister = resolveOrRegister;
        _currentUser = currentUser;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Checks that the watchlist is the user's, gets the stock's listing (registering it if it's new), adds it, then
    /// saves.
    /// </summary>
    /// <remarks>
    /// Ownership comes first, so a watchlist that isn't the user's never leads to a provider call or a registration. A
    /// new listing is saved by its registration before the stock is added, so that path saves twice.
    /// </remarks>
    /// <exception cref="UnauthorizedAccessException">No user is signed in.</exception>
    /// <exception cref="WatchlistNotFoundException">
    /// The watchlist doesn't exist or isn't the user's. The stock isn't looked up then.
    /// </exception>
    /// <exception cref="StockListingNotFoundException">
    /// The exchange isn't supported, or the catalogue doesn't list the symbol on it.
    /// </exception>
    /// <exception cref="MarketDataUnavailableException">
    /// The stock is new and a provider couldn't be reached to register it; nothing is added.
    /// </exception>
    /// <exception cref="StockMarket.Domain.Exceptions.StockAlreadyInWatchlistException">
    /// The listing is already in the watchlist; nothing is saved.
    /// </exception>
    public async Task HandleAsync(
        AddStockToWatchlistCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command, nameof(command));
        ArgumentNullException.ThrowIfNull(command.Stock, nameof(command.Stock));

        Guid userId = _currentUser.UserId ??
            throw new UnauthorizedAccessException("User must be authenticated.");

        var watchlist = await _repository
            .GetWatchlistByIdAsync(command.WatchlistId, cancellationToken);

        if (watchlist is null || watchlist.UserId != userId)
        {
            throw new WatchlistNotFoundException(command.WatchlistId);
        }

        var stockListingId = await _resolveOrRegister
            .HandleAsync(new ResolveOrRegisterStockListingCommand(command.Stock), cancellationToken);

        watchlist.AddStock(stockListingId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
