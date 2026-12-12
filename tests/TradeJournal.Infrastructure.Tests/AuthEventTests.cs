using Microsoft.AspNetCore.Identity;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Acceptance criterion 4: sign-in, sign-out and failed sign-in are audited.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AuthEventTests(PostgresFixture fixture)
{
    private const string Password = "Passw0rd!x";

    [Fact]
    public async Task Successful_sign_in_writes_a_login_row_with_ip_and_correlation_id()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var user = await host.CreateUserAsync("ann@example.com", Password, Roles.User);

        await using (var scope = host.Scope(principal: null, ip: "203.0.113.7", correlationId: "corr-login"))
        {
            var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
            (await signIn.PasswordSignInAsync("ann@example.com", Password, false, lockoutOnFailure: true)).Succeeded.Should().BeTrue();
        }

        var row = (await host.AuditRowsAsync(q => q.Where(e => e.Action == AuditAction.Login))).Single();
        row.UserId.Should().Be(user.Id);
        row.UserName.Should().Be("ann@example.com");
        row.IpAddress.Should().Be("203.0.113.7");
        row.CorrelationId.Should().Be("corr-login");
        row.OccurredAtUtc.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        row.AfterJson.Should().NotContain(Password);
    }

    [Fact]
    public async Task Wrong_password_writes_login_failed_with_the_tried_email_and_never_the_password()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var user = await host.CreateUserAsync("ann@example.com", Password, Roles.User);

        await using (var scope = host.Scope(principal: null, ip: "203.0.113.8", correlationId: "corr-bad"))
        {
            var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
            (await signIn.PasswordSignInAsync("ann@example.com", "wrong-Passw0rd", false, lockoutOnFailure: true)).Succeeded.Should().BeFalse();
        }

        var row = (await host.AuditRowsAsync(q => q.Where(e => e.Action == AuditAction.LoginFailed))).Single();
        row.UserId.Should().Be(user.Id);
        row.UserName.Should().Be("ann@example.com");
        row.IpAddress.Should().Be("203.0.113.8");
        row.CorrelationId.Should().Be("corr-bad");
        row.AfterJson.Should().Contain("InvalidPassword").And.NotContain("wrong-Passw0rd");
        (await host.AuditRowsAsync(q => q.Where(e => e.Action == AuditAction.Login))).Should().BeEmpty();
    }

    [Fact]
    public async Task Unknown_email_writes_login_failed_with_the_tried_email_and_no_user()
    {
        await using var host = await TestHost.CreateAsync(fixture);

        await using (var scope = host.Scope(principal: null, ip: "203.0.113.9"))
        {
            var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
            (await signIn.PasswordSignInAsync("nobody@example.com", "whatever-1A", false, lockoutOnFailure: true)).Succeeded.Should().BeFalse();
        }

        var row = (await host.AuditRowsAsync(q => q.Where(e => e.Action == AuditAction.LoginFailed))).Single();
        row.UserId.Should().BeNull();
        row.UserName.Should().Be("nobody@example.com");
        row.AfterJson.Should().Contain("nobody@example.com").And.NotContain("whatever-1A");
    }

    [Fact]
    public async Task Sign_out_writes_a_logout_row()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var user = await host.CreateUserAsync("ann@example.com", Password, Roles.User);

        await using (var scope = host.Scope(TestHost.Principal(user.Id, user.Email!, Roles.User), ip: "203.0.113.10", correlationId: "corr-out"))
        {
            var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
            await signIn.SignOutAsync();
        }

        var row = (await host.AuditRowsAsync(q => q.Where(e => e.Action == AuditAction.Logout))).Single();
        row.UserId.Should().Be(user.Id);
        row.UserName.Should().Be("ann@example.com");
        row.IpAddress.Should().Be("203.0.113.10");
        row.CorrelationId.Should().Be("corr-out");
    }
}
