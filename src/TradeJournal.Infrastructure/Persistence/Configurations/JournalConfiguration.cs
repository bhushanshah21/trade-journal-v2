using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TradeJournal.Domain.Journal;
using TradeJournal.Infrastructure.Identity;

namespace TradeJournal.Infrastructure.Persistence.Configurations;

internal sealed class TradeLabelConfiguration : IEntityTypeConfiguration<TradeLabel>
{
    /// <summary>One name per user and kind, ignoring case.</summary>
    public const string UniqueNameIndex = "ux_trade_labels_owner_kind_name";

    public void Configure(EntityTypeBuilder<TradeLabel> builder)
    {
        builder.ToTable("trade_labels");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Kind).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(l => l.Name).HasMaxLength(LabelName.MaxLength).IsRequired();
        builder.Property(l => l.NormalizedName).HasMaxLength(LabelName.MaxLength).IsRequired();
        builder.Property(l => l.CreatedAtUtc).IsRequired();
        builder.Property(l => l.UpdatedAtUtc).IsRequired();
        builder.HasOne<AppUser>().WithMany().HasForeignKey(l => l.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(l => new { l.OwnerUserId, l.Kind, l.NormalizedName }).IsUnique().HasDatabaseName(UniqueNameIndex);
    }
}

internal sealed class TradeLabelLinkConfiguration : IEntityTypeConfiguration<TradeLabelLink>
{
    public const string UniqueLinkIndex = "ux_trade_label_links_trade_id_label_id";

    public void Configure(EntityTypeBuilder<TradeLabelLink> builder)
    {
        builder.ToTable("trade_label_links");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.HasOne<TradeLabel>().WithMany().HasForeignKey(l => l.LabelId).OnDelete(DeleteBehavior.Restrict);

        // The unique index leads with trade_id, so it also serves lookups by trade.
        builder.HasIndex(l => new { l.TradeId, l.LabelId }).IsUnique().HasDatabaseName(UniqueLinkIndex);
        builder.HasIndex(l => l.LabelId);
    }
}

internal sealed class TradeScreenshotConfiguration : IEntityTypeConfiguration<TradeScreenshot>
{
    public const string SizeCheck = "ck_trade_screenshots_size_bytes_range";
    public const string SequenceCheck = "ck_trade_screenshots_sequence_range";

    public void Configure(EntityTypeBuilder<TradeScreenshot> builder)
    {
        builder.ToTable("trade_screenshots", t =>
        {
            t.HasCheckConstraint(SizeCheck, $"size_bytes BETWEEN 1 AND {TradeScreenshot.MaxSizeBytes}");
            t.HasCheckConstraint(SequenceCheck, $"sequence BETWEEN 0 AND {TradeScreenshot.MaxPerTrade - 1}");
        });

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Format).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(s => s.Sha256).HasColumnType("character(64)").IsRequired();
        builder.Property(s => s.Caption).HasMaxLength(ScreenshotCaption.MaxLength);
        builder.Property(s => s.Sequence).HasColumnType("smallint");
        builder.HasIndex(s => new { s.TradeId, s.Sequence });
    }
}

/// <summary>The image bytes: read only by the screenshot request, deleted by the database with their screenshot.</summary>
internal sealed class TradeScreenshotContentConfiguration : IEntityTypeConfiguration<TradeScreenshotContent>
{
    public void Configure(EntityTypeBuilder<TradeScreenshotContent> builder)
    {
        builder.ToTable("trade_screenshot_contents");
        builder.HasKey(c => c.ScreenshotId);
        builder.Property(c => c.ScreenshotId).ValueGeneratedNever();
        builder.Property(c => c.Bytes).HasColumnType("bytea").IsRequired();
        builder.HasOne<TradeScreenshot>().WithOne().HasForeignKey<TradeScreenshotContent>(c => c.ScreenshotId).OnDelete(DeleteBehavior.Cascade);
    }
}
