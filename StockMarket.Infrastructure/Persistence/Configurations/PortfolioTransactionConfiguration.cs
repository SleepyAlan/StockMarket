using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockMarket.Domain.Entities;

namespace StockMarket.Infrastructure.Persistence.Configurations;

public sealed class PortfolioTransactionConfiguration :
    IEntityTypeConfiguration<PortfolioTransaction>
{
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
