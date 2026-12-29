using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.Identity;

namespace StockMarket.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="Portfolio"/> to the Portfolios table: the key, the name and currency columns, the owner
/// relationship, and the unique (UserId, Name) index.
/// </summary>
/// <remarks>
/// The name column uses the database's default collation, which on SQL Server ignores case, so "Retirement" and
/// "retirement" collide in the index just as they do in the create handler's duplicate check. Deleting an
/// account deletes its portfolios.
/// </remarks>
public sealed class PortfolioConfiguration : IEntityTypeConfiguration<Portfolio>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<Portfolio> builder)
    {
        builder.ToTable("Portfolios");

        builder.HasKey(x => x.PortfolioId);
        builder.Property(x => x.PortfolioId)
            .ValueGeneratedNever(); // Generating id in the domain layer, so EF should not generate it

        builder.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(Portfolio.NameMaxLength);

        builder.Property(x => x.Currency)
            .IsRequired()
            .HasConversion(v => v.Value, v => new CurrencyCode(v))
            .HasMaxLength(3);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deleting a portfolio deletes its transactions.
        builder.HasMany(x => x.Transactions)
            .WithOne()
            .HasForeignKey(x => x.PortfolioId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Transactions)
            .HasField("_transactions")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => new { x.UserId, x.Name })
            .IsUnique();
    }
}
