using Microsoft.EntityFrameworkCore;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Watchlists;
using System.Collections;
using System.Reflection;
using System.Timers;

namespace StockMarket.Infrastructure.Persistence.Queries;

public sealed class WatchlistQueries : IWatchlistQueries
{
    private readonly ApplicationDbContext _db;

    public WatchlistQueries(ApplicationDbContext db)
    {
        _db = db;
    }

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

    public async Task<WatchlistDetails?> GetDetailsAsync(
        Guid userId,
        Guid watchlistId,
        CancellationToken cancellationToken = default)
    {
        // Get the watchlist name and id
        string? watchListName = await _db.Watchlists
            .AsNoTracking()
            .Where(w => w.UserId == userId && w.WatchlistId == watchlistId)
            .Select(x => x.Name)
            .SingleOrDefaultAsync(cancellationToken);

        if (watchListName is null) return null;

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
            ).ToListAsync(cancellationToken)
            ?? []; // Return an empty list if null

        return new WatchlistDetails(
            Id: watchlistId,
            Name: watchListName,
            Stocks: stocks
        );
    }
}
