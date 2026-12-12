using TradeJournal.Application.Auditing;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Users;
using TradeJournal.Domain.Users;

namespace TradeJournal.Application.Tests;

/// <summary>
/// QA defect 1: claims only identify the caller; roles and lockout come from the store on every request,
/// so a demotion or a lock applies to the next command even while the cookie or circuit is stale.
/// </summary>
public sealed class AccessRevocationTests
{
    [Fact]
    public async Task A_demoted_admin_with_a_stale_admin_claim_is_refused_and_nothing_runs()
    {
        var bobId = Guid.NewGuid();
        var harness = new AppHarness(FakeCurrentUser.Admin(bobId));
        harness.Users.Users[bobId] = ("bob@example.com", [Roles.User], false);
        var carol = harness.Users.Add("carol@example.com", Roles.Admin, Roles.User);

        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new ListUsersQuery())).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new RemoveUserFromRoleCommand(carol, Roles.Admin))).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new LockUserCommand(carol))).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new GetAuditEntriesQuery(new AuditEntryFilter()))).Should().ThrowAsync<ForbiddenException>();

        harness.Users.Calls.Should().Be(0);
        harness.Audit.Calls.Should().Be(0);
        harness.Users.Users[carol].Roles.Should().Contain(Roles.Admin);
        harness.Users.Users[carol].Locked.Should().BeFalse();
    }

    [Fact]
    public async Task A_locked_user_is_refused_even_for_their_own_preferences()
    {
        var bobId = Guid.NewGuid();
        var harness = new AppHarness(FakeCurrentUser.User(bobId));
        harness.Users.Users[bobId] = ("bob@example.com", [Roles.User], true);

        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new SetHideDollarAmountsCommand(true))).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new GetMyPreferencesQuery())).Should().ThrowAsync<ForbiddenException>();
        harness.Preferences.Hide.Should().BeEmpty();
    }

    [Fact]
    public async Task A_locked_admin_is_refused_admin_commands()
    {
        var adminId = Guid.NewGuid();
        var harness = new AppHarness(FakeCurrentUser.Admin(adminId));
        harness.Users.Users[adminId] = ("admin@example.com", [Roles.Admin, Roles.User], true);

        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new ListUsersQuery())).Should().ThrowAsync<ForbiddenException>();
        harness.Users.Calls.Should().Be(0);
    }

    [Fact]
    public async Task A_caller_whose_account_no_longer_exists_is_refused()
    {
        var goneId = Guid.NewGuid();
        var harness = new AppHarness(FakeCurrentUser.User(goneId));
        harness.Users.Deleted.Add(goneId);

        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new SetHideDollarAmountsCommand(true))).Should().ThrowAsync<ForbiddenException>();
        harness.Preferences.Hide.Should().BeEmpty();
    }

    [Fact]
    public async Task A_promoted_user_still_needs_the_admin_claim_from_a_fresh_sign_in_or_page_load()
    {
        // The store says Admin, but the claims don't yet: both must agree, so the stale circuit is refused
        // until the cookie is refreshed (the web host re-reads roles on every request).
        var bobId = Guid.NewGuid();
        var harness = new AppHarness(FakeCurrentUser.User(bobId));
        harness.Users.Users[bobId] = ("bob@example.com", [Roles.Admin, Roles.User], false);

        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new ListUsersQuery())).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task An_admin_whose_store_roles_match_is_allowed()
    {
        var adminId = Guid.NewGuid();
        var harness = new AppHarness(FakeCurrentUser.Admin(adminId));
        harness.Users.Users[adminId] = ("admin@example.com", [Roles.Admin, Roles.User], false);

        (await harness.Dispatcher.Send(new ListUsersQuery())).Should().ContainSingle();
    }
}
