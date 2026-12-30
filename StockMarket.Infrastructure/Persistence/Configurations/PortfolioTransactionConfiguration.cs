using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockMarket.Domain.Entities;

namespace StockMarket.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="PortfolioTransaction"/> to the PortfolioTransactions table: the key, the type stored by name, the
/// amount's precision, the check constraint and the unique (PortfolioId, Sequence) index.
/// </summary>
/// <remarks>
/// The relationship to the portfolio, with its cascade delete, is in <see cref="PortfolioConfiguration"/>. The check
/// constraint is built from the enum's names, so adding a transaction type changes it and needs a migration.
/// </remarks>
public sealed class PortfolioTransactionConfiguration :
    IEntityTypeConfiguration<PortfolioTransaction>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<PortfolioTransaction> builder)
    {
        builder.ToTable("PortfolioTransactions", t =>
        {
            var allowedTypes = string.Join(
                ", ",
                Enum.GetNames<PortfolioTransactionType>().Select(x => $"N'{x}'"));

            t.HasCheckConstraint(
                "CK_PortfolioTransactions_Type",
                $"""
                [{nameof(PortfolioTransaction.Type)}] IN ({allowedTypes})
                AND [{nameof(PortfolioTransaction.Amount)}] > 0
                """);
        });

        builder.HasKey(x => x.PortfolioTransactionId);
        builder.Property(x => x.PortfolioTransactionId).ValueGeneratedNever();

        builder.Property(x => x.Type)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(x => x.Date)
            .IsRequired();

        builder.Property(x => x.Amount)
            .IsRequired()
            .HasPrecision(19, 4);


        builder.HasIndex(x => new { x.PortfolioId, x.Sequence })
            .IsUnique();
    }
}
