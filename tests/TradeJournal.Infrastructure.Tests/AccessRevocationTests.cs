using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Users;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>
/// Fixes for QA defects 1 to 4, through the real pipeline and database: stale claims after a demotion or a lock,
/// the last-admin race, the first hide-$ save race, and the actor of an anonymous failed sign-in.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AccessRevocationTests(PostgresFixture fixture)
{
    private const string Password = "Passw0rd!x";

    [Fact]
    public async Task A_demoted_admin_with_stale_admin_claims_is_refused_every_admin_request()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var bob = await host.CreateAdminAsync("bob@example.com");

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin, Roles.User)))
        {
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new RemoveUserFromRoleCommand(bob.Id, Roles.Admin));
        }

        // Bob's cookie or circuit still says Admin.
        await using (var scope = host.Scope(TestHost.Principal(bob.Id, bob.Email!, Roles.Admin, Roles.User)))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            await FluentActions.Awaiting(() => dispatcher.Send(new ListUsersQuery())).Should().ThrowAsync<ForbiddenException>();
            await FluentActions.Awaiting(() => dispatcher.Send(new LockUserCommand(admin.Id))).Should().ThrowAsync<ForbiddenException>();
            await FluentActions.Awaiting(() => dispatcher.Send(new AddUserToRoleCommand(bob.Id, Roles.Admin))).Should().ThrowAsync<ForbiddenException>();
        }

        var access = await ReadAccessAsync(host, admin.Id);
        access!.IsLockedOut.Should().BeFalse();
        (await ReadAccessAsync(host, bob.Id))!.Roles.Should().Equal(Roles.User);
    }

    [Fact]
    public async Task A_locked_user_with_a_live_session_is_refused_and_their_security_stamp_changes()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var bob = await host.CreateUserAsync("bob@example.com", Password, Roles.User);
        var stampBefore = await SecurityStampAsync(host, bob.Id);

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin, Roles.User)))
        {
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new LockUserCommand(bob.Id));
        }

        // The changed stamp is what makes the cookie validator sign Bob out on his next request.
        (await SecurityStampAsync(host, bob.Id)).Should().NotBe(stampBefore);
        (await ReadAccessAsync(host, bob.Id))!.IsLockedOut.Should().BeTrue();

        await using (var scope = host.Scope(TestHost.Principal(bob.Id, bob.Email!, Roles.User)))
        {
            await FluentActions.Awaiting(() => scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SetHideDollarAmountsCommand(true)))
                .Should().ThrowAsync<ForbiddenException>();
        }
    }

    [Fact]
    public async Task Role_changes_keep_the_security_stamp_so_the_user_is_not_signed_out()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var bob = await host.CreateUserAsync("bob@example.com", Password, Roles.User);
        var stampBefore = await SecurityStampAsync(host, bob.Id);

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin, Roles.User)))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            await dispatcher.Send(new AddUserToRoleCommand(bob.Id, Roles.Admin));
            (await ReadAccessAsync(host, bob.Id))!.Roles.Should().BeEquivalentTo([Roles.Admin, Roles.User]);
            await dispatcher.Send(new RemoveUserFromRoleCommand(bob.Id, Roles.Admin));
        }

        (await SecurityStampAsync(host, bob.Id)).Should().Be(stampBefore);
        (await ReadAccessAsync(host, bob.Id))!.Roles.Should().Equal(Roles.User);
    }

    [Fact]
    public async Task Concurrent_removals_from_a_role_always_leave_one_member()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admins = new[]
        {
            await host.CreateAdminAsync("a@example.com"),
            await host.CreateAdminAsync("b@example.com"),
            await host.CreateAdminAsync("c@example.com"),
        };

        var scopes = admins.Select(_ => host.Scope(TestHost.Principal(Guid.NewGuid(), "system-test"))).ToList();
        try
        {
            var results = await Task.WhenAll(admins.Select((a, i) =>
                scopes[i].ServiceProvider.GetRequiredService<IUserAdminService>().RemoveFromRoleUnlessLastAsync(a.Id, Roles.Admin, CancellationToken.None)));

            results.Count(r => r).Should().Be(2);
            results.Count(r => !r).Should().Be(1);
        }
        finally
        {
            foreach (var scope in scopes)
            {
                await scope.DisposeAsync();
            }
        }

        await using var check = host.Scope();
        (await check.ServiceProvider.GetRequiredService<IUserAdminService>().CountUsersInRoleAsync(Roles.Admin, CancellationToken.None)).Should().Be(1);
        (await host.AuditRowsAsync(q => q.Where(e => e.Action == AuditAction.RoleRemoved))).Should().HaveCount(2);
    }

    [Fact]
    public async Task Concurrent_first_hide_dollar_saves_write_one_row_and_one_create_audit()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var ann = await host.CreateUserAsync("ann@example.com", Password, Roles.User);

        await using var s1 = host.Scope(TestHost.Principal(ann.Id, ann.Email!, Roles.User));
        await using var s2 = host.Scope(TestHost.Principal(ann.Id, ann.Email!, Roles.User));
        await Task.WhenAll(
            s1.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SetHideDollarAmountsCommand(true)),
            s2.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SetHideDollarAmountsCommand(true)));

        (await s1.ServiceProvider.GetRequiredService<IDispatcher>().Send(new GetMyPreferencesQuery())).HideDollarAmounts.Should().BeTrue();
        var rows = await host.AuditRowsAsync(q => q.Where(e => e.EntityType == "UserPreferences"));
        rows.Should().ContainSingle().Which.Action.Should().Be(AuditAction.Create);
    }

    [Fact]
    public async Task An_anonymous_wrong_password_records_no_actor_and_the_account_as_owner()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var victim = await host.CreateUserAsync("victim@example.com", Password, Roles.User);
        var before = (await host.AuditRowsAsync()).Count;

        await using (var scope = host.Scope(principal: null, ip: "198.51.100.7", correlationId: "corr-wrong"))
        {
            var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
            (await signIn.PasswordSignInAsync("victim@example.com", "Wrong-Passw0rd", false, lockoutOnFailure: true)).Succeeded.Should().BeFalse();
        }

        var update = (await host.AuditRowsAsync()).Skip(before).Single(r => r.Action == AuditAction.Update && r.EntityType == "User");
        update.UserId.Should().BeNull();
        update.UserName.Should().BeNull();
        update.OwnerUserId.Should().Be(victim.Id);
        update.EntityKey.Should().Be(victim.Id.ToString());
        update.IpAddress.Should().Be("198.51.100.7");
        update.CorrelationId.Should().Be("corr-wrong");
        update.AfterJson.Compact().Should().Contain("\"AccessFailedCount\":1");
    }

    private static async Task<UserAccess?> ReadAccessAsync(TestHost host, Guid userId)
    {
        await using var scope = host.Scope();
        return await scope.ServiceProvider.GetRequiredService<IUserAccessReader>().GetAsync(userId, CancellationToken.None);
    }

    private static async Task<string?> SecurityStampAsync(TestHost host, Guid userId)
    {
        await using var context = host.RawContext();
        return await context.Users.Where(u => u.Id == userId).Select(u => u.SecurityStamp).SingleAsync();
    }
}
