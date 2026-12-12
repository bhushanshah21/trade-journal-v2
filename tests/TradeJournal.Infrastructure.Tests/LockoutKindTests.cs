using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Users;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>
/// Defect 6: Identity's automatic lockout (wrong passwords) only refuses new sign-ins on the form; an admin lock
/// refuses commands and ends live sessions. Checked through the access reader, the pipeline and the circuit validator.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class LockoutKindTests(PostgresFixture fixture)
{
    private const string Password = "Passw0rd!x";

    [Fact]
    public async Task An_automatic_lockout_keeps_live_sessions_working_but_still_refuses_the_sign_in_form()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var adminSession = await SignedInPrincipalAsync(host, admin.Id);

        await LockOutByWrongPasswordsAsync(host, "admin@example.com");

        (await ReadAccessAsync(host, admin.Id))!.IsLockedOut.Should().BeFalse("an automatic lockout is not an admin lock");
        (await IsSessionValidAsync(host, adminSession)).Should().BeTrue("the circuit must not be signed out by someone else's wrong passwords");

        await using (var scope = host.Scope(adminSession))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            await FluentActions.Awaiting(() => dispatcher.Send(new ListUsersQuery())).Should().NotThrowAsync("the only admin can still administer");
            await FluentActions.Awaiting(() => dispatcher.Send(new SetHideDollarAmountsCommand(true))).Should().NotThrowAsync();
        }

        await using (var scope = host.Scope(principal: null))
        {
            var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
            var result = await signIn.PasswordSignInAsync("admin@example.com", Password, false, lockoutOnFailure: true);
            result.Succeeded.Should().BeFalse("the sign-in form still refuses during the automatic lockout");
            result.IsLockedOut.Should().BeTrue();
        }
    }

    [Fact]
    public async Task An_admin_lock_refuses_commands_and_ends_sessions_even_with_a_current_security_stamp()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var bob = await host.CreateUserAsync("bob@example.com", Password, Roles.User);
        var sessionBeforeLock = await SignedInPrincipalAsync(host, bob.Id);

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin, Roles.User)))
        {
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new LockUserCommand(bob.Id));
        }

        // A principal built after the lock carries the new stamp, so only the lock itself can refuse it.
        var sessionAfterLock = await SignedInPrincipalAsync(host, bob.Id);

        (await ReadAccessAsync(host, bob.Id))!.IsLockedOut.Should().BeTrue();
        (await IsSessionValidAsync(host, sessionBeforeLock)).Should().BeFalse();
        (await IsSessionValidAsync(host, sessionAfterLock)).Should().BeFalse("an admin lock ends sessions on its own");

        await using (var scope = host.Scope(sessionAfterLock))
        {
            await FluentActions.Awaiting(() => scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SetHideDollarAmountsCommand(true)))
                .Should().ThrowAsync<ForbiddenException>();
        }

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin, Roles.User)))
        {
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new UnlockUserCommand(bob.Id));
        }

        (await ReadAccessAsync(host, bob.Id))!.IsLockedOut.Should().BeFalse();
        (await IsSessionValidAsync(host, sessionAfterLock)).Should().BeTrue("unlocking lets a session with the current stamp continue");
    }

    [Fact]
    public async Task The_admin_lock_end_survives_the_database_round_trip()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var bob = await host.CreateUserAsync("bob@example.com", Password, Roles.User);

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin, Roles.User)))
        {
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new LockUserCommand(bob.Id));
        }

        await using var context = host.RawContext();
        var stored = await context.Users.AsNoTracking().SingleAsync(u => u.Id == bob.Id);
        AdminLock.IsActive(stored).Should().BeTrue($"stored lockout end was {stored.LockoutEnd:O}");
    }

    [Theory]
    [InlineData(true, null, false)]
    [InlineData(true, 5, false)]
    [InlineData(true, 60 * 24 * 365 * 50, false)]
    [InlineData(false, int.MaxValue, false)]
    [InlineData(true, int.MaxValue, true)]
    public void Only_a_max_value_lockout_end_counts_as_an_admin_lock(bool enabled, int? minutesFromNow, bool expected)
    {
        DateTimeOffset? end = minutesFromNow switch
        {
            null => null,
            int.MaxValue => AdminLock.Until,
            { } minutes => DateTimeOffset.UtcNow.AddMinutes(minutes),
        };

        AdminLock.IsActive(enabled, end).Should().Be(expected);
    }

    private static async Task LockOutByWrongPasswordsAsync(TestHost host, string email)
    {
        await using var scope = host.Scope(principal: null, ip: "203.0.113.9");
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
        var last = SignInResult.Failed;
        for (var i = 0; i < 5; i++)
        {
            last = await signIn.PasswordSignInAsync(email, "Wrong-Passw0rd", false, lockoutOnFailure: true);
        }

        last.IsLockedOut.Should().BeTrue("precondition: the automatic lockout kicked in");
    }

    /// <summary>The principal a real sign-in would put in the cookie: id, roles and the current security stamp.</summary>
    private static async Task<ClaimsPrincipal> SignedInPrincipalAsync(TestHost host, Guid userId)
    {
        await using var scope = host.Scope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByIdAsync(userId.ToString());
        return await scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<AppUser>>().CreateAsync(user!);
    }

    private static async Task<bool> IsSessionValidAsync(TestHost host, ClaimsPrincipal principal)
    {
        await using var scope = host.Scope();
        return await scope.ServiceProvider.GetRequiredService<SessionValidator>().IsValidAsync(principal);
    }

    private static async Task<UserAccess?> ReadAccessAsync(TestHost host, Guid userId)
    {
        await using var scope = host.Scope();
        return await scope.ServiceProvider.GetRequiredService<IUserAccessReader>().GetAsync(userId, CancellationToken.None);
    }
}
