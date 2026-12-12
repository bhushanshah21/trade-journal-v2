using Microsoft.EntityFrameworkCore;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;
using TradeJournal.Infrastructure.Persistence;

namespace TradeJournal.Infrastructure.Tests.Support;

/// <summary>Test-only audited entity: database-generated key, a [Money] field and an [AuditIgnore] field.</summary>
public sealed class TestWidget : IAuditable, IOwnedByUser
{
    public int Id { get; set; }

    public Guid OwnerUserId { get; set; }

    public string Name { get; set; } = string.Empty;

    [Money]
    public decimal Amount { get; set; }

    public string Currency { get; set; } = "USD";

    [AuditIgnore]
    public string? ApiToken { get; set; }
}

public sealed class TestAppDbContext(DbContextOptions<TestAppDbContext> options) : AppDbContext(options)
{
    public DbSet<TestWidget> Widgets => Set<TestWidget>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<TestWidget>(b =>
        {
            b.ToTable("test_widgets");
            b.Property(w => w.Id).UseIdentityAlwaysColumn();
        });
    }
}
