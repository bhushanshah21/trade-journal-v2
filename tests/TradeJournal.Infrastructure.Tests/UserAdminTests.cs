using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Settings;
using TradeJournal.Application.Users;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Acceptance criteria 5, 6, 7, 8 and 9 through the real dispatcher and database.</summary>
[Collection(PostgresCollection.Name)]
public sealed class UserAdminTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Admin_grants_and_revokes_admin_and_both_are_audited_with_actor_and_target()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var bob = await host.CreateUserAsync("bob@example.com", "Passw0rd!x", Roles.User);

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin, Roles.User), correlationId: "corr-roles"))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            await dispatcher.Send(new AddUserToRoleCommand(bob.Id, Roles.Admin));
            (await dispatcher.Send(new ListUsersQuery())).Single(u => u.Id == bob.Id).Roles.Should().Contain(Roles.Admin);

            await dispatcher.Send(new RemoveUserFromRoleCommand(bob.Id, Roles.Admin));
            (await dispatcher.Send(new ListUsersQuery())).Single(u => u.Id == bob.Id).Roles.Should().Equal(Roles.User);
        }

        var rows = await host.AuditRowsAsync(q => q.Where(e => e.EntityType == "UserRole" && e.UserId == admin.Id));
        rows.Select(r => r.Action).Should().Equal(AuditAction.RoleAdded, AuditAction.RoleRemoved);
        rows.Should().AllSatisfy(r =>
        {
            r.UserName.Should().Be("admin@example.com");
            r.EntityKey.Should().Be(bob.Id.ToString());
            r.OwnerUserId.Should().Be(bob.Id);
            r.CorrelationId.Should().Be("corr-roles");
        });
        rows[0].AfterJson.Compact().Should().Contain("\"Role\":\"Admin\"").And.Contain("bob@example.com");
        rows[1].BeforeJson.Should().Contain(bob.Id.ToString());
        rows[1].AfterJson.Compact().Should().Contain("\"Role\":\"Admin\"");
    }

    [Fact]
    public async Task Only_admin_cannot_remove_their_own_admin_role_and_nothing_changes()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var before = (await host.AuditRowsAsync()).Count;

        await using var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin));
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        await FluentActions.Awaiting(() => dispatcher.Send(new RemoveUserFromRoleCommand(admin.Id, Roles.Admin)))
            .Should().ThrowAsync<BusinessRuleException>();

        (await dispatcher.Send(new ListUsersQuery())).Single(u => u.Id == admin.Id).Roles.Should().Contain(Roles.Admin);
        (await host.AuditRowsAsync()).Should().HaveCount(before);
    }

    [Fact]
    public async Task Lock_and_unlock_are_applied_and_audited()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var bob = await host.CreateUserAsync("bob@example.com", "Passw0rd!x", Roles.User);

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin)))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            await dispatcher.Send(new LockUserCommand(bob.Id));
            (await dispatcher.Send(new ListUsersQuery())).Single(u => u.Id == bob.Id).IsLockedOut.Should().BeTrue();
            await dispatcher.Send(new UnlockUserCommand(bob.Id));
            (await dispatcher.Send(new ListUsersQuery())).Single(u => u.Id == bob.Id).IsLockedOut.Should().BeFalse();
        }

        var rows = await host.AuditRowsAsync(q => q.Where(e => e.EntityType == "User" && e.Action == AuditAction.Update && e.EntityKey == bob.Id.ToString()));
        rows.Should().HaveCountGreaterThanOrEqualTo(2);
        rows.Should().OnlyContain(r => r.UserId == admin.Id);
        rows.First().AfterJson.Should().Contain("LockoutEnd");
        rows.Last().AfterJson.Compact().Should().Contain("\"LockoutEnd\":null");
    }

    [Fact]
    public async Task Target_count_is_saved_by_admin_and_out_of_range_values_are_refused()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        await using var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin));
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        await dispatcher.Send(new SetTradeTargetCountCommand(5));
        (await dispatcher.Send(new GetTradeTargetCountQuery())).Should().Be(5);

        foreach (var bad in new[] { 0, 11 })
        {
            (await FluentActions.Awaiting(() => dispatcher.Send(new SetTradeTargetCountCommand(bad)))
                .Should().ThrowAsync<RequestValidationException>())
                .Which.Errors.Should().ContainKey(nameof(SetTradeTargetCountCommand.Count));
        }

        (await dispatcher.Send(new GetTradeTargetCountQuery())).Should().Be(5);
        (await host.AuditRowsAsync(q => q.Where(e => e.Action == AuditAction.SettingChanged))).Should().HaveCount(1);
    }

    [Fact]
    public async Task Hide_dollar_amounts_is_saved_for_the_current_user_only()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var ann = await host.CreateUserAsync("ann@example.com", "Passw0rd!x", Roles.User);
        var bob = await host.CreateUserAsync("bob@example.com", "Passw0rd!x", Roles.User);

        await using (var scope = host.Scope(TestHost.Principal(ann.Id, ann.Email!, Roles.User)))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            await dispatcher.Send(new SetHideDollarAmountsCommand(true));
            (await dispatcher.Send(new GetMyPreferencesQuery())).HideDollarAmounts.Should().BeTrue();
        }

        await using (var scope = host.Scope(TestHost.Principal(bob.Id, bob.Email!, Roles.User)))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            (await dispatcher.Send(new GetMyPreferencesQuery())).HideDollarAmounts.Should().BeFalse();
        }

        var row = (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == "UserPreferences"))).Single();
        row.UserId.Should().Be(ann.Id);
        row.OwnerUserId.Should().Be(ann.Id);
    }

    [Fact]
    public async Task Non_admin_is_refused_every_admin_command_and_query_and_nothing_changes()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var user = await host.CreateUserAsync("user@example.com", "Passw0rd!x", Roles.User);
        var before = (await host.AuditRowsAsync()).Count;
        await using var scope = host.Scope(TestHost.Principal(user.Id, user.Email!, Roles.User));
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        await FluentActions.Awaiting(() => dispatcher.Send(new ListUsersQuery())).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => dispatcher.Send(new AddUserToRoleCommand(user.Id, Roles.Admin))).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => dispatcher.Send(new SetTradeTargetCountCommand(5))).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => dispatcher.Send(new LockUserCommand(user.Id))).Should().ThrowAsync<ForbiddenException>();

        (await host.AuditRowsAsync()).Should().HaveCount(before);
        (await dispatcher.Send(new GetTradeTargetCountQuery())).Should().Be(3);
    }
}
