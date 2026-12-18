using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Settings;
using TradeJournal.Infrastructure.Identity;

namespace TradeJournal.Infrastructure.Persistence;

public class AppDbContext : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>
{
    public const string AuditSchema = "audit";

    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    /// <summary>For derived test contexts that add test-only entities.</summary>
    protected AppDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<AppSetting> AppSettings => Set<AppSetting>();

    public DbSet<Domain.Users.UserPreferences> UserPreferences => Set<Domain.Users.UserPreferences>();

    public DbSet<Domain.Portfolios.Portfolio> Portfolios => Set<Domain.Portfolios.Portfolio>();

    public DbSet<Domain.Trades.Trade> Trades => Set<Domain.Trades.Trade>();

    public DbSet<Domain.Trades.TradeFill> TradeFills => Set<Domain.Trades.TradeFill>();

    public DbSet<Domain.Trades.TradeStop> TradeStops => Set<Domain.Trades.TradeStop>();

    public DbSet<Domain.Trades.TradeTarget> TradeTargets => Set<Domain.Trades.TradeTarget>();

    public DbSet<Domain.Journal.TradeLabel> TradeLabels => Set<Domain.Journal.TradeLabel>();

    public DbSet<Domain.Journal.TradeLabelLink> TradeLabelLinks => Set<Domain.Journal.TradeLabelLink>();

    public DbSet<Domain.Journal.TradeScreenshot> TradeScreenshots => Set<Domain.Journal.TradeScreenshot>();

    public DbSet<Domain.Journal.TradeScreenshotContent> TradeScreenshotContents => Set<Domain.Journal.TradeScreenshotContent>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Identity tables in snake_case like everything else.
        builder.Entity<AppUser>().ToTable("users");
        builder.Entity<IdentityRole<Guid>>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");

        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
