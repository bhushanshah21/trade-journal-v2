using Microsoft.AspNetCore.Identity;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Users;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Tests.Support;
using Xunit.Abstractions;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>QA re-verification of the rework 1 fixes for the foundation milestone.</summary>
[Collection(PostgresCollection.Name)]
public sealed class QaReworkTests(PostgresFixture fixture, ITestOutputHelper output)
{
    private const string Password = "Passw0rd!x";

    [Fact]
    public async Task Anonymous_failed_sign_in_still_writes_the_counter_update_with_no_actor_and_the_account_as_owner()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var victim = await host.CreateUserAsync("victim@example.com", Password, Roles.User);
        var before = (await host.AuditRowsAsync()).Count;

        await using (var scope = host.Scope(principal: null, ip: "198.51.100.66"))
        {
            var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
            (await signIn.PasswordSignInAsync("victim@example.com", "Wrong-Passw0rd", false, lockoutOnFailure: true)).Succeeded.Should().BeFalse();
        }

        var rows = (await host.AuditRowsAsync()).Skip(before).ToList();
        var update = rows.Should().ContainSingle(r => r.Action == AuditAction.Update && r.EntityType == "User",
            "the failed-attempt counter change must still be audited after the actor fix").Subject;
        update.UserId.Should().BeNull();
        update.UserName.Should().BeNull();
        update.OwnerUserId.Should().Be(victim.Id);
        update.IpAddress.Should().Be("198.51.100.66");
        update.BeforeJson.Should().Contain("\"AccessFailedCount\": 0");
        update.AfterJson.Should().Contain("\"AccessFailedCount\": 1");
        rows.Should().ContainSingle(r => r.Action == AuditAction.LoginFailed);
    }

    [Fact]
    public async Task Self_registration_is_still_attributed_to_the_new_account()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var ann = new AppUser { UserName = "ann@example.com", Email = "ann@example.com" };
        await using (var scope = host.Scope(principal: null, ip: "192.0.2.10"))
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            (await users.CreateAsync(ann, Password)).Succeeded.Should().BeTrue();
            (await users.AddToRoleAsync(ann, Roles.User)).Succeeded.Should().BeTrue();
        }

        var rows = await host.AuditRowsAsync(q => q.Where(e => e.OwnerUserId == ann.Id));
        rows.Should().Contain(r => r.Action == AuditAction.Create && r.EntityType == "User" && r.UserId == ann.Id);
        rows.Should().Contain(r => r.Action == AuditAction.RoleAdded && r.UserId == ann.Id);
    }

    [Fact]
    public async Task A_demoted_admin_with_a_stale_admin_claim_is_refused_admin_queries_at_once()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var root = await host.CreateAdminAsync("root@example.com");
        var bob = await host.CreateAdminAsync("bob@example.com");

        await using (var scope = host.Scope(TestHost.Principal(root.Id, root.Email!, Roles.Admin, Roles.User)))
        {
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new RemoveUserFromRoleCommand(bob.Id, Roles.Admin));
        }

        // Bob's cookie or circuit still says Admin.
        await using var stale = host.Scope(TestHost.Principal(bob.Id, bob.Email!, Roles.Admin, Roles.User));
        var dispatcher = stale.ServiceProvider.GetRequiredService<IDispatcher>();
        await FluentActions.Awaiting(() => dispatcher.Send(new LockUserCommand(root.Id))).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Concurrent_first_time_hide_dollar_amounts_saves_never_crash_over_many_attempts()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var user = await host.CreateUserAsync($"u{attempt}@example.com", Password, Roles.User);
            await using var s1 = host.Scope(TestHost.Principal(user.Id, user.Email!, Roles.User));
            await using var s2 = host.Scope(TestHost.Principal(user.Id, user.Email!, Roles.User));
            var results = await Task.WhenAll(
                Capture(() => s1.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SetHideDollarAmountsCommand(true))),
                Capture(() => s2.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SetHideDollarAmountsCommand(true))));
            output.WriteLine($"attempt {attempt}: {string.Join(", ", results.Select(r => r?.GetType().Name ?? "ok"))}");

            results.Should().AllSatisfy(r => r.Should().BeNull("both saves are an upsert of the same value"));
            (await s1.ServiceProvider.GetRequiredService<IDispatcher>().Send(new GetMyPreferencesQuery())).HideDollarAmounts.Should().BeTrue();

            // Exactly one Create row for the preferences, no orphan row from the losing insert.
            var prefRows = await host.AuditRowsAsync(q => q.Where(e => e.OwnerUserId == user.Id && e.EntityType == "UserPreferences"));
            prefRows.Count(r => r.Action == AuditAction.Create).Should().Be(1);
        }
    }

    /// <summary>
    /// Identity's automatic lockout (5 wrong passwords) exists to slow password guessing on the sign-in form.
    /// It must not let an anonymous caller stop a user who is already signed in from working.
    /// </summary>
    [Fact]
    public async Task Anonymous_wrong_passwords_do_not_block_a_signed_in_users_commands()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var bob = await host.CreateUserAsync("bob@example.com", Password, Roles.User);

        await using (var attacker = host.Scope(principal: null, ip: "203.0.113.9"))
        {
            var signIn = attacker.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
            SignInResult last = SignInResult.Failed;
            for (var i = 0; i < 5; i++)
            {
                last = await signIn.PasswordSignInAsync("bob@example.com", "Wrong-Passw0rd", false, lockoutOnFailure: true);
            }

            last.IsLockedOut.Should().BeTrue("precondition: the automatic lockout kicked in");
        }

        await using var session = host.Scope(TestHost.Principal(bob.Id, bob.Email!, Roles.User));
        var error = await Capture(() => session.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SetHideDollarAmountsCommand(true)));
        output.WriteLine(error?.ToString() ?? "ok");
        error.Should().BeNull("an anonymous caller's wrong passwords must not lock a signed-in user out of their own session");
    }

    private static async Task<Exception?> Capture(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}
