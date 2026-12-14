using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;
using StockMarket.Infrastructure.Identity;

namespace StockMarket.Infrastructure.Persistence.Configurations;

public sealed class PortfolioConfiguration : IEntityTypeConfiguration<Portfolio>
{
    public void Configure(EntityTypeBuilder<Portfolio> builder)
    {
        builder.ToTable("Portfolios");

        builder.HasKey(x => x.PortfolioId);
        builder.Property(x => x.PortfolioId)
            .ValueGeneratedNever(); // Generating id in the domain layer, so EF should not generate it\

        builder.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(Portfolio.NameMaxLength);

        builder.Property(x => x.Currency)
            .IsRequired()
            .HasConversion(v => v.Value, v => new CurrencyCode(v))
            .HasMaxLength(3); // Assuming ISO 4217 currency codes

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.UserId, x.Name })
            .IsUnique();
    }
}
