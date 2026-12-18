using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TradeJournal.Domain.Portfolios;
using TradeJournal.Domain.Trades;
using TradeJournal.Infrastructure.Identity;

namespace TradeJournal.Infrastructure.Persistence.Configurations;

internal sealed class TradeConfiguration : IEntityTypeConfiguration<Trade>
{
    public const string InstrumentFieldsCheck = "ck_trades_instrument_fields";

    public void Configure(EntityTypeBuilder<Trade> builder)
    {
        builder.ToTable("trades", t =>
        {
            t.HasCheckConstraint("ck_trades_rating_range", "rating IS NULL OR rating BETWEEN 1 AND 5");
            t.HasCheckConstraint("ck_trades_planned_entry_positive", "planned_entry_price IS NULL OR planned_entry_price > 0");
            t.HasCheckConstraint(
                InstrumentFieldsCheck,
                "(instrument = 'Stock' AND option_type IS NULL AND strike_price IS NULL AND expiration_date IS NULL AND multiplier = 1) OR "
                + "(instrument = 'Option' AND option_type IS NOT NULL AND strike_price IS NOT NULL AND expiration_date IS NOT NULL "
                + "AND multiplier BETWEEN 1 AND 10000)");
            t.HasCheckConstraint("ck_trades_strike_positive", "strike_price IS NULL OR strike_price > 0");
        });

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Instrument).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(t => t.Symbol).HasMaxLength(Symbol.MaxLength).IsRequired();
        builder.Property(t => t.Direction).HasConversion<string>().HasMaxLength(10).IsRequired();

        // Option contract fields: plain columns, so the audit interceptor records them with the trade. Stocks have
        // multiplier 1 and nulls; existing rows get multiplier 1 from the default.
        builder.Property(t => t.Multiplier).IsRequired().HasDefaultValue(ContractMultiplier.Stock);
        builder.Property(t => t.OptionType).HasConversion<string>().HasMaxLength(4);
        builder.Property(t => t.StrikePrice).HasPrecision(19, 4);
        builder.Property(t => t.ExpirationDate).HasColumnType("date");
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

        // Tags and mistakes, and screenshot metadata (never the bytes), load with the trade too.
        builder.HasMany(t => t.LabelLinks).WithOne().HasForeignKey(l => l.TradeId).OnDelete(DeleteBehavior.ClientCascade);
        builder.HasMany(t => t.Screenshots).WithOne().HasForeignKey(s => s.TradeId).OnDelete(DeleteBehavior.ClientCascade);
        builder.Navigation(t => t.LabelLinks).HasField("_labelLinks").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(t => t.Screenshots).HasField("_screenshots").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(t => t.InitialStop);
        builder.Ignore(t => t.ActiveStop);
        builder.Ignore(t => t.Contract);
        builder.Ignore(t => t.IsOption);
        builder.Ignore(t => t.DisplayName);
        builder.Ignore(t => t.LabelIds);

        builder.HasIndex(t => new { t.OwnerUserId, t.Status });
        builder.HasIndex(t => new { t.OwnerUserId, t.PortfolioId });
        builder.HasIndex(t => new { t.OwnerUserId, t.Symbol });
        builder.HasIndex(t => new { t.OwnerUserId, t.Instrument });
        builder.HasIndex(t => new { t.OwnerUserId, t.ExpirationDate }).HasFilter("instrument = 'Option'");

        // Journal filters by open or close date; the setup index on upper(setup) is an expression index, created in SQL
        // by the AddJournal migration because EF can't model it.
        builder.HasIndex(t => new { t.OwnerUserId, t.OpenedAtUtc });
        builder.HasIndex(t => new { t.OwnerUserId, t.ClosedAtUtc });

        builder.HasQueryFilter(t => !t.IsDeleted);
    }
}

internal sealed class TradeFillConfiguration : IEntityTypeConfiguration<TradeFill>
{
    public const string PriceByReasonCheck = "ck_trade_fills_price_by_reason";

    public void Configure(EntityTypeBuilder<TradeFill> builder)
    {
        builder.ToTable("trade_fills", t =>
        {
            t.HasCheckConstraint("ck_trade_fills_quantity_positive", "quantity > 0");
            t.HasCheckConstraint(PriceByReasonCheck, "(reason = 'Expired' AND price = 0) OR (reason <> 'Expired' AND price > 0)");
            t.HasCheckConstraint("ck_trade_fills_fees_not_negative", "fees >= 0");
        });

        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Side).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(f => f.Quantity).HasPrecision(19, 4);
        builder.Property(f => f.Price).HasPrecision(19, 4);
        builder.Property(f => f.Fees).HasPrecision(19, 4);

        // Existing fills get Trade from the default.
        builder.Property(f => f.Reason).HasConversion<string>().HasMaxLength(10).IsRequired().HasDefaultValue(FillReason.Trade);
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
