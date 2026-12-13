using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TradeJournal.Domain.Portfolios;
using TradeJournal.Domain.Trades;
using TradeJournal.Infrastructure.Identity;

namespace TradeJournal.Infrastructure.Persistence.Configurations;

internal sealed class TradeConfiguration : IEntityTypeConfiguration<Trade>
{
    public void Configure(EntityTypeBuilder<Trade> builder)
    {
        builder.ToTable("trades", t =>
        {
            t.HasCheckConstraint("ck_trades_rating_range", "rating IS NULL OR rating BETWEEN 1 AND 5");
            t.HasCheckConstraint("ck_trades_planned_entry_positive", "planned_entry_price IS NULL OR planned_entry_price > 0");
        });

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Instrument).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(t => t.Symbol).HasMaxLength(Symbol.MaxLength).IsRequired();
        builder.Property(t => t.Direction).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(t => t.Style).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(t => t.PlannedEntryPrice).HasPrecision(19, 4);
        builder.Property(t => t.Setup).HasMaxLength(TradeText.SetupMaxLength);
        builder.Property(t => t.Notes).HasMaxLength(TradeText.NotesMaxLength);
        builder.Property(t => t.Rating).HasColumnType("smallint");
        builder.Property(t => t.CreatedAtUtc).IsRequired();
        builder.Property(t => t.UpdatedAtUtc).IsRequired();
        builder.Property(t => t.IsDeleted).HasDefaultValue(false);

        // PostgreSQL's xmin system column as the optimistic concurrency token.
        builder.Property(t => t.Version).HasColumnName("xmin").HasColumnType("xid").IsRowVersion();

        builder.HasOne<Portfolio>().WithMany().HasForeignKey(t => t.PortfolioId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(t => t.OwnerUserId).OnDelete(DeleteBehavior.Restrict);

        // Children are loaded with the trade and changed only through Trade's methods (backing fields).
        builder.HasMany(t => t.Fills).WithOne().HasForeignKey(f => f.TradeId).OnDelete(DeleteBehavior.ClientCascade);
        builder.HasMany(t => t.Stops).WithOne().HasForeignKey(s => s.TradeId).OnDelete(DeleteBehavior.ClientCascade);
        builder.HasMany(t => t.Targets).WithOne().HasForeignKey(x => x.TradeId).OnDelete(DeleteBehavior.ClientCascade);
        builder.Navigation(t => t.Fills).HasField("_fills").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(t => t.Stops).HasField("_stops").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(t => t.Targets).HasField("_targets").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(t => t.InitialStop);
        builder.Ignore(t => t.ActiveStop);

        builder.HasIndex(t => new { t.OwnerUserId, t.Status });
        builder.HasIndex(t => new { t.OwnerUserId, t.PortfolioId });
        builder.HasIndex(t => new { t.OwnerUserId, t.Symbol });

        builder.HasQueryFilter(t => !t.IsDeleted);
    }
}

internal sealed class TradeFillConfiguration : IEntityTypeConfiguration<TradeFill>
{
    public void Configure(EntityTypeBuilder<TradeFill> builder)
    {
        builder.ToTable("trade_fills", t =>
        {
            t.HasCheckConstraint("ck_trade_fills_quantity_positive", "quantity > 0");
            t.HasCheckConstraint("ck_trade_fills_price_positive", "price > 0");
            t.HasCheckConstraint("ck_trade_fills_fees_not_negative", "fees >= 0");
        });

        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Side).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(f => f.Quantity).HasPrecision(19, 4);
        builder.Property(f => f.Price).HasPrecision(19, 4);
        builder.Property(f => f.Fees).HasPrecision(19, 4);
        builder.HasIndex(f => new { f.TradeId, f.ExecutedAtUtc });
    }
}

internal sealed class TradeStopConfiguration : IEntityTypeConfiguration<TradeStop>
{
    public const string InitialStopIndex = "ux_trade_stops_trade_id_initial";

    public void Configure(EntityTypeBuilder<TradeStop> builder)
    {
        builder.ToTable("trade_stops", t => t.HasCheckConstraint("ck_trade_stops_price_positive", "price > 0"));

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Price).HasPrecision(19, 4);
        builder.HasIndex(s => s.TradeId).HasDatabaseName(InitialStopIndex).IsUnique().HasFilter("is_initial");
    }
}

internal sealed class TradeTargetConfiguration : IEntityTypeConfiguration<TradeTarget>
{
    public void Configure(EntityTypeBuilder<TradeTarget> builder)
    {
        builder.ToTable("trade_targets", t =>
        {
            t.HasCheckConstraint("ck_trade_targets_number_range", "number BETWEEN 1 AND 10");
            t.HasCheckConstraint("ck_trade_targets_price_positive", "price > 0");
            t.HasCheckConstraint("ck_trade_targets_percent_range", "percent > 0 AND percent <= 100");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Number).HasColumnType("smallint");
        builder.Property(x => x.Price).HasPrecision(19, 4);
        builder.Property(x => x.Percent).HasPrecision(5, 2);
        builder.HasIndex(x => new { x.TradeId, x.Number }).IsUnique();
    }
}
