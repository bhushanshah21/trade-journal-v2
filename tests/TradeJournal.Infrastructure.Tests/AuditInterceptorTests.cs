using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Settings;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Settings;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Auditing;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Persistence;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

[Collection(PostgresCollection.Name)]
public sealed class AuditInterceptorTests(PostgresFixture fixture)
{
    private static readonly string[] Secrets = ["PasswordHash", "SecurityStamp", "ConcurrencyStamp"];

    [Fact]
    public async Task Registering_a_user_writes_a_create_row_without_secrets()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        AppUser user;
        await using (var scope = host.Scope(principal: null, ip: "192.0.2.10", correlationId: "corr-register"))
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            user = new AppUser { UserName = "new@example.com", Email = "new@example.com" };
            (await users.CreateAsync(user, "Sup3r-secret!")).Succeeded.Should().BeTrue();
            (await users.AddToRoleAsync(user, Roles.User)).Succeeded.Should().BeTrue();
        }

        var rows = await host.AuditRowsAsync(q => q.Where(e => e.OwnerUserId == user.Id));
        var create = rows.Single(r => r.EntityType == "User" && r.Action == AuditAction.Create);
        create.EntityKey.Should().Be(user.Id.ToString());
        create.BeforeJson.Should().BeNull();
        create.UserId.Should().Be(user.Id, "a self-registration is attributed to the new account");
        create.UserName.Should().Be("new@example.com");
        create.IpAddress.Should().Be("192.0.2.10");
        create.CorrelationId.Should().Be("corr-register");
        create.OccurredAtUtc.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        using (var after = JsonDocument.Parse(create.AfterJson!))
        {
            after.RootElement.GetProperty("Email").GetString().Should().Be("new@example.com");
        }

        foreach (var secret in Secrets)
        {
            create.AfterJson.Should().NotContain(secret);
        }

        create.AfterJson.Should().NotContain("Sup3r-secret!");

        var roleAdded = rows.Single(r => r.Action == AuditAction.RoleAdded);
        roleAdded.EntityType.Should().Be("UserRole");
        roleAdded.UserId.Should().Be(user.Id);
        roleAdded.AfterJson.Compact().Should().Contain("\"Role\":\"User\"");
    }

    [Fact]
    public async Task Updating_a_user_writes_only_changed_fields_and_password_change_without_hash()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var user = await host.CreateUserAsync("bob@example.com");

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin)))
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var loaded = (await users.FindByIdAsync(user.Id.ToString()))!;
            (await users.SetLockoutEndDateAsync(loaded, new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero))).Succeeded.Should().BeTrue();
            (await users.ChangePasswordAsync(loaded, "Passw0rd!x", "N3w-passw0rd!")).Succeeded.Should().BeTrue();
        }

        var updates = await host.AuditRowsAsync(q => q.Where(e => e.EntityType == "User" && e.Action == AuditAction.Update && e.EntityKey == user.Id.ToString()));
        updates.Should().HaveCount(2);

        var lockRow = updates[0];
        lockRow.UserId.Should().Be(admin.Id);
        lockRow.UserName.Should().Be("admin@example.com");
        lockRow.AfterJson.Should().Contain("LockoutEnd").And.Contain("2030");
        lockRow.AfterJson.Should().NotContain("Email", "only changed fields are recorded on update");

        var passwordRow = updates[1];
        passwordRow.AfterJson.Compact().Should().Contain("\"PasswordChanged\":true");
        foreach (var row in updates)
        {
            foreach (var secret in Secrets)
            {
                row.BeforeJson.Should().NotContain(secret);
                row.AfterJson.Should().NotContain(secret);
            }
        }
    }

    [Fact]
    public async Task Deleting_a_user_writes_a_delete_row_with_before_values_and_no_secrets()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var user = await host.CreateUserAsync("gone@example.com");

        await using (var scope = host.Scope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            (await users.DeleteAsync((await users.FindByIdAsync(user.Id.ToString()))!)).Succeeded.Should().BeTrue();
        }

        var delete = (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == "User" && e.Action == AuditAction.Delete))).Single();
        delete.EntityKey.Should().Be(user.Id.ToString());
        delete.AfterJson.Should().BeNull();
        delete.BeforeJson.Should().Contain("gone@example.com");
        foreach (var secret in Secrets)
        {
            delete.BeforeJson.Should().NotContain(secret);
        }
    }

    [Fact]
    public async Task Changing_the_target_count_writes_setting_changed_with_before_and_after()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin)))
        {
            await scope.ServiceProvider.GetRequiredService<IAppSettingsRepository>()
                .SetValueAsync(AppSettingKeys.TradeTargetCount, "5", CancellationToken.None);
        }

        var row = (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(AppSetting)))).Single();
        row.Action.Should().Be(AuditAction.SettingChanged);
        row.EntityKey.Should().Be(AppSettingKeys.TradeTargetCount);
        row.UserId.Should().Be(admin.Id);
        Value(row.BeforeJson).Should().Be("3");
        Value(row.AfterJson).Should().Be("5");

        static string? Value(string? json)
        {
            using var doc = JsonDocument.Parse(json!);
            return doc.RootElement.GetProperty("Value").GetString();
        }
    }

    [Fact]
    public async Task User_preferences_create_update_and_delete_each_write_the_right_row()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var user = await host.CreateUserAsync("pref@example.com");
        var principal = TestHost.Principal(user.Id, user.Email!, Roles.User);

        await using (var scope = host.Scope(principal))
        {
            var prefs = scope.ServiceProvider.GetRequiredService<IUserPreferencesRepository>();
            await prefs.SetHideDollarAmountsAsync(user.Id, true, CancellationToken.None);
            await prefs.SetHideDollarAmountsAsync(user.Id, false, CancellationToken.None);

            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var context = await factory.CreateDbContextAsync();
            context.UserPreferences.Remove(await context.UserPreferences.SingleAsync(p => p.UserId == user.Id));
            await context.SaveChangesAsync();
        }

        var rows = await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(UserPreferences)));
        rows.Select(r => r.Action).Should().Equal(AuditAction.Create, AuditAction.Update, AuditAction.Delete);
        rows.Should().AllSatisfy(r =>
        {
            r.OwnerUserId.Should().Be(user.Id);
            r.UserId.Should().Be(user.Id);
            r.EntityKey.Should().Be(user.Id.ToString());
        });
        rows[0].AfterJson.Compact().Should().Contain("\"HideDollarAmounts\":true");
        rows[1].BeforeJson.Compact().Should().Contain("\"HideDollarAmounts\":true");
        rows[1].AfterJson.Compact().Should().Contain("\"HideDollarAmounts\":false");
        rows[2].BeforeJson.Compact().Should().Contain("\"HideDollarAmounts\":false");
        rows[2].AfterJson.Should().BeNull();
    }

    [Fact]
    public async Task A_failure_later_in_the_same_save_rolls_back_the_audit_rows()
    {
        await using var host = await TestHost.CreateAsync(fixture);

        await using (var scope = host.Scope())
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var context = await factory.CreateDbContextAsync();
            var setting = await context.AppSettings.SingleAsync(s => s.Key == AppSettingKeys.TradeTargetCount);
            setting.Update("7", DateTimeOffset.UtcNow);
            context.UserPreferences.Add(new UserPreferences(Guid.NewGuid())); // no such user: FK violation

            var act = () => context.SaveChangesAsync();
            await act.Should().ThrowAsync<DbUpdateException>();
        }

        (await host.AuditRowsAsync()).Should().BeEmpty();
        await using var check = host.RawContext();
        (await check.AppSettings.SingleAsync(s => s.Key == AppSettingKeys.TradeTargetCount)).Value.Should().Be("3");
    }

    [Fact]
    public async Task Database_generated_keys_are_filled_in_and_audit_ignore_fields_are_excluded()
    {
        var connectionString = await fixture.CreateEmptyDatabaseAsync();
        await using (var setup = new TestAppDbContext(WidgetOptions(connectionString, interceptor: null)))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        await using var host = await TestHost.CreateAsync(fixture, connectionString: connectionString);
        var owner = Guid.NewGuid();
        TestWidget widget;
        await using (var scope = host.Scope(TestHost.Principal(owner, "owner@example.com", Roles.User)))
        {
            var interceptor = scope.ServiceProvider.GetRequiredService<AuditSaveChangesInterceptor>();
            await using var context = new TestAppDbContext(WidgetOptions(connectionString, interceptor));
            widget = new TestWidget { OwnerUserId = owner, Name = "w", Amount = 1234.56m, ApiToken = "tok-very-secret" };
            context.Widgets.Add(widget);
            await context.SaveChangesAsync();
            context.ChangeTracker.HasChanges().Should().BeFalse();
        }

        widget.Id.Should().BePositive();
        var row = (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(TestWidget)))).Single();
        row.Action.Should().Be(AuditAction.Create);
        row.EntityKey.Should().Be(widget.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        row.OwnerUserId.Should().Be(owner);
        row.AfterJson.Should().Contain("1234.56");
        row.AfterJson.Should().NotContain("ApiToken").And.NotContain("tok-very-secret");
    }

    internal static DbContextOptions<TestAppDbContext> WidgetOptions(string connectionString, AuditSaveChangesInterceptor? interceptor)
    {
        var builder = new DbContextOptionsBuilder<TestAppDbContext>();
        DependencyInjection.ConfigureDbContext(builder, connectionString);
        if (interceptor is not null)
        {
            builder.AddInterceptors(interceptor);
        }

        return builder.Options;
    }
}
