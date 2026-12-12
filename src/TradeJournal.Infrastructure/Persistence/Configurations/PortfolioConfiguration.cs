using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TradeJournal.Domain.Portfolios;
using TradeJournal.Infrastructure.Identity;

namespace TradeJournal.Infrastructure.Persistence.Configurations;

internal sealed class PortfolioConfiguration : IEntityTypeConfiguration<Portfolio>
{
    /// <summary>
    /// Unique per owner on lower(name) among portfolios that aren't deleted. An expression index, so it is created by
    /// raw SQL in the AddPortfolios migration and named here for mapping unique violations.
    /// </summary>
    public const string ActiveNameIndex = "ux_portfolios_owner_lower_name_active";

    public void Configure(EntityTypeBuilder<Portfolio> builder)
    {
        builder.ToTable("portfolios", t =>
        {
            t.HasCheckConstraint("ck_portfolios_starting_balance_positive", "starting_balance > 0");
            t.HasCheckConstraint("ck_portfolios_currency_code_format", "currency_code ~ '^[A-Z]{3}$'");
        });

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(PortfolioName.MaxLength).IsRequired();
        builder.Property(p => p.CurrencyCode).HasColumnType("char(3)").IsRequired();
        builder.Property(p => p.StartingBalance).HasPrecision(19, 4);
        builder.Property(p => p.CreatedAtUtc).IsRequired();
        builder.Property(p => p.UpdatedAtUtc).IsRequired();
        builder.Property(p => p.IsDeleted).HasDefaultValue(false);
        builder.Ignore(p => p.Currency);

        // PostgreSQL's xmin system column as the optimistic concurrency token.
        builder.Property(p => p.Version).HasColumnName("xmin").HasColumnType("xid").IsRowVersion();

        builder.HasOne<AppUser>().WithMany().HasForeignKey(p => p.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => p.OwnerUserId);

        builder.HasQueryFilter(p => !p.IsDeleted);
    }
}
