using Microsoft.AspNetCore.Identity;
using TradeJournal.Application.Auditing;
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

/// <summary>QA edge cases for the foundation milestone: concurrency, invalid input and audit attribution.</summary>
[Collection(PostgresCollection.Name)]
public sealed class QaEdgeCaseTests(PostgresFixture fixture, ITestOutputHelper output)
{
    private const string Password = "Passw0rd!x";

    [Fact]
    public async Task Failed_sign_in_by_an_anonymous_caller_is_not_attributed_to_the_account_owner_as_actor()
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
        foreach (var r in rows)
        {
            output.WriteLine($"{r.Action} {r.EntityType} actor={r.UserId}/{r.UserName} owner={r.OwnerUserId} before={r.BeforeJson} after={r.AfterJson}");
        }

        // An anonymous caller changed the account (failed-attempt counter). The "who" of a CRUD row must not
        // claim the account owner did it.
        rows.Where(r => r.Action == AuditAction.Update && r.EntityType == "User")
            .Should().AllSatisfy(r => r.UserId.Should().NotBe(victim.Id, "the owner did not make this change; an anonymous caller did"));
    }

    [Fact]
    public async Task Successful_sign_in_rows_are_reported()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await host.CreateUserAsync("ann@example.com", Password, Roles.User);
        var before = (await host.AuditRowsAsync()).Count;

        await using (var scope = host.Scope(principal: null))
        {
            var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
            (await signIn.PasswordSignInAsync("ann@example.com", Password, false, lockoutOnFailure: true)).Succeeded.Should().BeTrue();
        }

        var rows = (await host.AuditRowsAsync()).Skip(before).ToList();
        foreach (var r in rows)
        {
            output.WriteLine($"{r.Action} {r.EntityType} actor={r.UserId}/{r.UserName} before={r.BeforeJson} after={r.AfterJson}");
        }

        rows.Should().ContainSingle(r => r.Action == AuditAction.Login);
        rows.Should().AllSatisfy(r => (r.AfterJson ?? string.Empty).Should().NotContain(Password));
    }

    [Fact]
    public async Task Two_admins_demoting_each_other_at_the_same_time_leave_at_least_one_admin()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await using var host = await TestHost.CreateAsync(fixture);
            var a = await host.CreateAdminAsync("a@example.com");
            var b = await host.CreateAdminAsync("b@example.com");

            await using var scopeA = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.Admin, Roles.User));
            await using var scopeB = host.Scope(TestHost.Principal(b.Id, b.Email!, Roles.Admin, Roles.User));
            var dispatcherA = scopeA.ServiceProvider.GetRequiredService<IDispatcher>();
            var dispatcherB = scopeB.ServiceProvider.GetRequiredService<IDispatcher>();

            var results = await Task.WhenAll(
                Capture(() => dispatcherA.Send(new RemoveUserFromRoleCommand(b.Id, Roles.Admin))),
                Capture(() => dispatcherB.Send(new RemoveUserFromRoleCommand(a.Id, Roles.Admin))));
            output.WriteLine($"attempt {attempt}: {string.Join(", ", results.Select(r => r?.GetType().Name ?? "ok"))}");

            await using var check = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.Admin));
            var users = check.ServiceProvider.GetRequiredService<IUserAdminService>();
            var adminCount = await users.CountUsersInRoleAsync(Roles.Admin, CancellationToken.None);
            adminCount.Should().BeGreaterThanOrEqualTo(1, $"the last admin can't be demoted (attempt {attempt})");
        }
    }

    [Fact]
    public async Task A_very_large_audit_page_index_is_refused_or_returns_an_empty_page()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");

        await using var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin));
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        var error = await Capture(async () =>
        {
            var page = await dispatcher.Send(new GetAuditEntriesQuery(new AuditEntryFilter(), int.MaxValue, 200));
            page.Items.Should().BeEmpty();
        });

        output.WriteLine(error?.ToString() ?? "no exception");
        (error is null or RequestValidationException).Should().BeTrue($"expected an empty page or a validation error, got {error?.GetType().Name}: {error?.Message}");
    }

    [Fact]
    public async Task Concurrent_first_time_hide_dollar_amounts_saves_do_not_crash()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var ann = await host.CreateUserAsync("ann@example.com", Password, Roles.User);

        await using var s1 = host.Scope(TestHost.Principal(ann.Id, ann.Email!, Roles.User));
        await using var s2 = host.Scope(TestHost.Principal(ann.Id, ann.Email!, Roles.User));
        var results = await Task.WhenAll(
            Capture(() => s1.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SetHideDollarAmountsCommand(true))),
            Capture(() => s2.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SetHideDollarAmountsCommand(true))));
        foreach (var r in results)
        {
            output.WriteLine(r?.ToString() ?? "ok");
        }

        (await s1.ServiceProvider.GetRequiredService<IDispatcher>().Send(new GetMyPreferencesQuery())).HideDollarAmounts.Should().BeTrue();
        // Developer (rework 1): OnlyContain fails on an empty collection, so as first written this test could only
        // pass if a save threw. The report's expected result allows both saves to succeed (an upsert), so the rule
        // is kept as "no exception other than BusinessRuleException may escape", which also accepts none.
        results.OfType<Exception>().Where(r => r is not BusinessRuleException).Should().BeEmpty("a raw DbUpdateException must not reach the UI");
    }

    [Fact]
    public async Task Signing_in_a_locked_user_is_refused_and_audited_as_locked_out()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var bob = await host.CreateUserAsync("bob@example.com", Password, Roles.User);

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin)))
        {
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new LockUserCommand(bob.Id));
        }

        await using (var scope = host.Scope(principal: null))
        {
            var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
            var result = await signIn.PasswordSignInAsync("bob@example.com", Password, false, lockoutOnFailure: true);
            result.Succeeded.Should().BeFalse();
            result.IsLockedOut.Should().BeTrue();
        }

        var row = (await host.AuditRowsAsync(q => q.Where(e => e.Action == AuditAction.LoginFailed))).Single();
        row.AfterJson.Should().Contain("LockedOut");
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
