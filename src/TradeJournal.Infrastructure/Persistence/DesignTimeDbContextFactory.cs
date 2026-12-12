using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TradeJournal.Infrastructure.Persistence;

/// <summary>Used by `dotnet ef` only. Adding a migration does not connect, so no credentials are needed here.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("TRADEJOURNAL_DESIGN_CONNECTION")
            ?? "Host=localhost;Database=tradejournal_design";
        var options = new DbContextOptionsBuilder<AppDbContext>();
        DependencyInjection.ConfigureDbContext(options, connectionString);
        return new AppDbContext(options.Options);
    }
}
