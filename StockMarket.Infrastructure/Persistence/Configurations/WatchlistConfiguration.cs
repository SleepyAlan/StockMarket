using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockMarket.Domain.Entities;
using StockMarket.Infrastructure.Identity;
namespace StockMarket.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="Watchlist"/> to the Watchlists table: the key, the name column, the owner and items relationships,
/// and the unique (UserId, Name) index.
/// </summary>
public sealed class WatchlistConfiguration : IEntityTypeConfiguration<Watchlist>
{
    public void Configure(EntityTypeBuilder<Watchlist> builder)
    {
        builder.ToTable("Watchlists");

        builder.HasKey(x => x.WatchlistId);
        builder.Property(x => x.WatchlistId)
            .ValueGeneratedNever(); // Generating id in the domain layer, so EF should not generate it

        // The entity's constant, so the column, the domain rule and the form's limit can't drift apart.
        builder.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(Watchlist.NameMaxLength);

        // Deleting an account deletes its watchlists.
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deleting a watchlist deletes its items.
        builder.HasMany(x => x.Items)
            .WithOne()
            .HasForeignKey(x => x.WatchlistId)
            .OnDelete(DeleteBehavior.Cascade);

        // EF reads and writes the private _items list; the public Items is only a read-only view of it.
        builder.Navigation(x => x.Items)
            .HasField("_items")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // One name per user. The column uses the database's default collation, which on SQL Server ignores case, so
        // "Tech" and "tech" collide here just as they do in CreateWatchlistHandler's duplicate check.
        builder.HasIndex(x => new
        {
            x.UserId,
            x.Name
        })
        .IsUnique();
    }
}
