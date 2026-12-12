using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Services;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Acceptance criteria 1 and 2: the admin is seeded only from configuration.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AdminSeederTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Without_seed_password_no_admin_is_created_and_a_warning_is_logged()
    {
        await using var host = await TestHost.CreateAsync(fixture, new Dictionary<string, string?> { ["Seed:AdminEmail"] = "admin@example.com" });

        var result = await host.Services.GetRequiredService<AdminSeeder>().SeedAsync();

        result.Should().Be(AdminSeedResult.NotConfigured);
        await using var context = host.RawContext();
        (await context.Users.CountAsync()).Should().Be(0);
        (await context.Roles.Select(r => r.Name).ToListAsync()).Should().BeEquivalentTo(Roles.All);
        host.Logs.Entries.Should().Contain(e => e.Level == LogLevel.Warning && e.Message.Contains("no admin user was seeded"));
    }

    [Fact]
    public async Task With_seed_configuration_the_admin_is_created_once_and_audited_as_the_system()
    {
        await using var host = await TestHost.CreateAsync(fixture, new Dictionary<string, string?>
        {
            ["Seed:AdminEmail"] = "admin@example.com",
            ["Seed:AdminPassword"] = "Adm1n-Passw0rd!",
        });

        // TestHost already ran the seeder once.
        var second = await host.Services.GetRequiredService<AdminSeeder>().SeedAsync();
        second.Should().Be(AdminSeedResult.AlreadyExists);

        await using var scope = host.Scope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var admin = await users.FindByEmailAsync("admin@example.com");
        admin.Should().NotBeNull();
        (await users.GetRolesAsync(admin!)).Should().BeEquivalentTo(Roles.Admin, Roles.User);
        (await users.CheckPasswordAsync(admin!, "Adm1n-Passw0rd!")).Should().BeTrue();

        var create = (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == "User" && e.Action == AuditAction.Create))).Single();
        create.UserId.Should().BeNull();
        create.UserName.Should().Be(CurrentUserContext.SystemUserName);
        create.AfterJson.Should().NotContain("PasswordHash").And.NotContain("Adm1n-Passw0rd!");
        host.Logs.Entries.Should().NotContain(e => e.Message.Contains("Adm1n-Passw0rd!"));
    }
}
