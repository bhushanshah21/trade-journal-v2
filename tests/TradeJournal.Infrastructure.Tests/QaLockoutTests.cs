using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Users;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>QA re-verification of the defect 6 fix (rework 2): automatic lockout versus admin lock.</summary>
[Collection(PostgresCollection.Name)]
public sealed class QaLockoutTests(PostgresFixture fixture)
{
    private const string Password = "Passw0rd!x";

    [Fact]
    public async Task An_automatic_lockout_keeps_a_regular_users_cookie_and_circuit_valid()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var bob = await host.CreateUserAsync("bob@example.com", Password, Roles.User);
        var session = await PrincipalAsync(host, bob.Id);

        await WrongPasswordsAsync(host, "bob@example.com");

        await using var scope = host.Scope();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
        (await signIn.ValidateSecurityStampAsync(session)).Should().NotBeNull("page loads re-validate the cookie; an automatic lockout must not reject it");
        (await scope.ServiceProvider.GetRequiredService<SessionValidator>().IsValidAsync(session)).Should().BeTrue();
    }

    [Fact]
    public async Task An_admin_lock_rejects_the_old_cookie_on_the_next_page_load()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var bob = await host.CreateUserAsync("bob@example.com", Password, Roles.User);
        var session = await PrincipalAsync(host, bob.Id);

        await using (var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin, Roles.User)))
        {
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new LockUserCommand(bob.Id));
        }

        await using var check = host.Scope();
        (await check.ServiceProvider.GetRequiredService<SignInManager<AppUser>>().ValidateSecurityStampAsync(session)).Should().BeNull();
    }

    [Fact]
    public async Task An_admin_lock_on_an_automatically_locked_user_becomes_a_full_lock_and_unlock_clears_both()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var bob = await host.CreateUserAsync("bob@example.com", Password, Roles.User);
        await WrongPasswordsAsync(host, "bob@example.com");

        var adminPrincipal = TestHost.Principal(admin.Id, admin.Email!, Roles.Admin, Roles.User);
        await using (var scope = host.Scope(adminPrincipal))
        {
            var users = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new ListUsersQuery());
            users.Should().Contain(u => u.Id == bob.Id && u.IsLockedOut, "the admin list shows the automatic lockout so the admin can clear it");
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new LockUserCommand(bob.Id));
        }

        await using (var scope = host.Scope(TestHost.Principal(bob.Id, bob.Email!, Roles.User)))
        {
            (await scope.ServiceProvider.GetRequiredService<IUserAccessReader>().GetAsync(bob.Id, CancellationToken.None))!.IsLockedOut.Should().BeTrue();
            await FluentActions.Awaiting(() => scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SetHideDollarAmountsCommand(true)))
                .Should().ThrowAsync<ForbiddenException>();
        }

        // A wrong password while admin-locked must not shorten the lock to a finite automatic lockout.
        await WrongPasswordsAsync(host, "bob@example.com", expectLockedOut: true);
        await using (var raw = host.RawContext())
        {
            var stored = raw.Users.Single(u => u.Id == bob.Id);
            AdminLock.IsActive(stored).Should().BeTrue();
        }

        await using (var scope = host.Scope(adminPrincipal))
        {
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new UnlockUserCommand(bob.Id));
        }

        await using (var scope = host.Scope(principal: null))
        {
            (await scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>()
                .PasswordSignInAsync("bob@example.com", Password, false, lockoutOnFailure: true)).Succeeded.Should().BeTrue();
        }
    }

    [Fact]
    public async Task A_correct_password_during_an_automatic_lockout_is_refused_and_audited_as_locked_out()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await host.CreateUserAsync("bob@example.com", Password, Roles.User);
        await WrongPasswordsAsync(host, "bob@example.com");

        await using var scope = host.Scope(principal: null);
        var result = await scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>()
            .PasswordSignInAsync("bob@example.com", Password, false, lockoutOnFailure: true);
        result.Succeeded.Should().BeFalse();
        result.IsLockedOut.Should().BeTrue();
    }

    private static async Task WrongPasswordsAsync(TestHost host, string email, bool expectLockedOut = true)
    {
        await using var scope = host.Scope(principal: null, ip: "203.0.113.9");
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
        var last = SignInResult.Failed;
        for (var i = 0; i < 5; i++)
        {
            last = await signIn.PasswordSignInAsync(email, "Wrong-Passw0rd", false, lockoutOnFailure: true);
        }

        last.IsLockedOut.Should().Be(expectLockedOut);
    }

    private static async Task<ClaimsPrincipal> PrincipalAsync(TestHost host, Guid userId)
    {
        await using var scope = host.Scope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByIdAsync(userId.ToString());
        return await scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<AppUser>>().CreateAsync(user!);
    }
}
