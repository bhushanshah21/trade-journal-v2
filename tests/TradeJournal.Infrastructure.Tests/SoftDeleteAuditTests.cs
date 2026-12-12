using Microsoft.EntityFrameworkCore;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Auditing;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Plan task 3: flipping IsDeleted on a soft-deletable entity is audited as Delete or Restore.</summary>
[Collection(PostgresCollection.Name)]
public sealed class SoftDeleteAuditTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Soft_delete_is_audited_as_delete_and_restore_as_restore_while_other_edits_stay_updates()
    {
        var connectionString = await fixture.CreateMigratedDatabaseAsync();
        await using (var setup = new TestAppDbContext(AuditInterceptorTests.WidgetOptions(connectionString, interceptor: null)))
        {
            await setup.Database.ExecuteSqlRawAsync(
                "CREATE TABLE test_soft_widgets (id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY, owner_user_id uuid NOT NULL, " +
                "name text NOT NULL, is_deleted boolean NOT NULL, deleted_at_utc timestamptz NULL, deleted_by_user_id uuid NULL)");
        }

        await using var host = await TestHost.CreateAsync(fixture, connectionString: connectionString);
        var owner = Guid.NewGuid();
        int id;
        await using (var scope = host.Scope(TestHost.Principal(owner, "owner@example.com", Roles.User)))
        {
            var interceptor = scope.ServiceProvider.GetRequiredService<AuditSaveChangesInterceptor>();
            await using var context = new TestAppDbContext(AuditInterceptorTests.WidgetOptions(connectionString, interceptor));
            var widget = new TestSoftWidget { OwnerUserId = owner, Name = "a" };
            context.SoftWidgets.Add(widget);
            await context.SaveChangesAsync();
            id = widget.Id;

            widget.Name = "b";
            await context.SaveChangesAsync();

            widget.IsDeleted = true;
            widget.DeletedAtUtc = DateTimeOffset.UtcNow;
            widget.DeletedByUserId = owner;
            await context.SaveChangesAsync();

            widget.IsDeleted = false;
            widget.DeletedAtUtc = null;
            widget.DeletedByUserId = null;
            await context.SaveChangesAsync();
        }

        var rows = await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(TestSoftWidget)));
        rows.Select(r => r.Action).Should().Equal(AuditAction.Create, AuditAction.Update, AuditAction.Delete, AuditAction.Restore);
        rows.Should().OnlyContain(r => r.EntityKey == id.ToString(System.Globalization.CultureInfo.InvariantCulture) && r.OwnerUserId == owner);

        var delete = rows[2];
        delete.BeforeJson.Compact().Should().Contain("\"IsDeleted\":false");
        delete.AfterJson.Compact().Should().Contain("\"IsDeleted\":true").And.Contain("DeletedByUserId");
        var restore = rows[3];
        restore.BeforeJson.Compact().Should().Contain("\"IsDeleted\":true");
        restore.AfterJson.Compact().Should().Contain("\"IsDeleted\":false");

        await using var raw = host.RawContext();
        (await raw.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM test_soft_widgets").SingleAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_real_delete_of_a_soft_deletable_entity_is_still_a_delete()
    {
        var connectionString = await fixture.CreateMigratedDatabaseAsync();
        await using (var setup = new TestAppDbContext(AuditInterceptorTests.WidgetOptions(connectionString, interceptor: null)))
        {
            await setup.Database.ExecuteSqlRawAsync(
                "CREATE TABLE test_soft_widgets (id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY, owner_user_id uuid NOT NULL, " +
                "name text NOT NULL, is_deleted boolean NOT NULL, deleted_at_utc timestamptz NULL, deleted_by_user_id uuid NULL)");
        }

        await using var host = await TestHost.CreateAsync(fixture, connectionString: connectionString);
        await using (var scope = host.Scope(TestHost.Principal(Guid.NewGuid(), "owner@example.com", Roles.User)))
        {
            var interceptor = scope.ServiceProvider.GetRequiredService<AuditSaveChangesInterceptor>();
            await using var context = new TestAppDbContext(AuditInterceptorTests.WidgetOptions(connectionString, interceptor));
            var widget = new TestSoftWidget { OwnerUserId = Guid.NewGuid(), Name = "a" };
            context.SoftWidgets.Add(widget);
            await context.SaveChangesAsync();
            context.SoftWidgets.Remove(widget);
            await context.SaveChangesAsync();
        }

        var rows = await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(TestSoftWidget)));
        rows.Select(r => r.Action).Should().Equal(AuditAction.Create, AuditAction.Delete);
        rows[1].BeforeJson.Should().NotBeNull();
        rows[1].AfterJson.Should().BeNull();
    }
}
