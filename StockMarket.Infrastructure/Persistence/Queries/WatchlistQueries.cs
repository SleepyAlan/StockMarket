using Microsoft.EntityFrameworkCore;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.Watchlists;

namespace StockMarket.Infrastructure.Persistence.Queries;

/// <summary>
/// The EF Core implementation of <see cref="IWatchlistQueries"/>: projections read straight from the database.
/// </summary>
public sealed class WatchlistQueries : IWatchlistQueries
{
    private readonly ApplicationDbContext _db;

    public WatchlistQueries(ApplicationDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Sorts before projecting: EF Core can't trace <c>WatchlistSummary.Name</c> back to a column through the record's
    /// constructor, so an OrderBy after the Select can't be translated to SQL.
    /// </remarks>
    public async Task<IReadOnlyList<WatchlistSummary>> GetByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await _db.Watchlists
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderBy(x => x.Name)
            .Select(x => new WatchlistSummary(x.WatchlistId, x.Name, x.Items.Count, x.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Two queries keep the two empty cases apart. The first finds the watchlist only if it's the user's (no row means
    /// null); the second reads its stocks, which may be none. One inner join from the watchlist to its items would find
    /// no rows for an empty watchlist and turn "no stocks yet" into a 404. Symbol and exchange are stored through value
    /// converters, so the sort uses those properties themselves: SQL can't reach into <c>.Value</c>.
    /// </remarks>
    public async Task<WatchlistDetails?> GetDetailsAsync(
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken = default)
    {
        string? watchlistName = await _db.Watchlists
            .AsNoTracking()
            .Where(w => w.UserId == userId && w.WatchlistId == watchlistId)
            .Select(x => x.Name)
            .SingleOrDefaultAsync(cancellationToken);

        if (watchlistName is null) return null;

        // Get the stocks in the watchlist
        IReadOnlyList<WatchlistStock> stocks = await (
            from watchlist in _db.Watchlists.AsNoTracking()
            join item in _db.WatchlistItems.AsNoTracking()
                on watchlist.WatchlistId equals item.WatchlistId
            join listing in _db.StockListings.AsNoTracking()
                on item.StockListingId equals listing.StockListingId
            join company in _db.Companies.AsNoTracking()
                on listing.CompanyId equals company.CompanyId
            where watchlist.WatchlistId == watchlistId
            orderby listing.Symbol, listing.Exchange
            select new WatchlistStock(
                listing.StockListingId,
                listing.Symbol,
                listing.Exchange,
                company.Name,
                item.AddedAtUtc)
            ).ToListAsync(cancellationToken);

        return new WatchlistDetails(
            Id: watchlistId,
            Name: watchlistName,
            Stocks: stocks
        );
    }

    /// <inheritdoc/>
    /// <remarks>
    /// One query. Each watchlist's flag is an EXISTS subquery: does any of its items point at a listing with this
    /// exchange and symbol? Matching through the listing, not by its id, lets a stock nobody has added answer false
    /// without looking it up first. The flag sits in the projection because a join from watchlists to items would drop
    /// the watchlists that have none. Sorted before projecting, as in <see cref="GetByUserIdAsync"/>.
    /// </remarks>
    public async Task<IReadOnlyList<WatchlistMembership>> GetMembershipsAsync(
        Guid userId,
        StockReference stock,
        CancellationToken cancellationToken = default)
    {
        return await (
            from watchlist in _db.Watchlists.AsNoTracking()
            where watchlist.UserId == userId
            orderby watchlist.Name
            select new WatchlistMembership(
                watchlist.WatchlistId,
                watchlist.Name,
                _db.WatchlistItems.Any(item =>
                    item.WatchlistId == watchlist.WatchlistId &&
                    _db.StockListings.Any(listing =>
                        listing.StockListingId == item.StockListingId &&
                        listing.Symbol == stock.Symbol &&
                        listing.Exchange == stock.Exchange))
            )
        ).ToListAsync(cancellationToken);
    }
}
