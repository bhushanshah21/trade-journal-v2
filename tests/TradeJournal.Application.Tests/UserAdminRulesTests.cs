using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Users;
using TradeJournal.Domain.Users;

namespace TradeJournal.Application.Tests;

/// <summary>Acceptance criteria 5 and 6: role changes and the last-admin rule.</summary>
public sealed class UserAdminRulesTests
{
    [Fact]
    public async Task Only_admin_cannot_remove_their_own_admin_role()
    {
        var setup = new AppHarness(FakeCurrentUser.Admin());
        var adminId = setup.Users.Add("admin@example.com", Roles.Admin, Roles.User);
        var harness = Rebind(setup, FakeCurrentUser.Admin(adminId));

        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new RemoveUserFromRoleCommand(adminId, Roles.Admin)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*own Admin role*");

        harness.Users.Users[adminId].Roles.Should().Contain(Roles.Admin);
        harness.Users.Calls.Should().Be(0);
    }

    [Fact]
    public async Task An_admin_cannot_remove_their_own_admin_role_even_with_other_admins()
    {
        var harness = new AppHarness(FakeCurrentUser.Admin());
        var me = harness.Users.Add("me@example.com", Roles.Admin);
        harness.Users.Add("other@example.com", Roles.Admin);
        harness = Rebind(harness, FakeCurrentUser.Admin(me));

        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new RemoveUserFromRoleCommand(me, Roles.Admin)))
            .Should().ThrowAsync<BusinessRuleException>();
        harness.Users.Users[me].Roles.Should().Contain(Roles.Admin);
    }

    [Fact]
    public async Task The_last_admin_cannot_be_demoted_by_anyone()
    {
        // The caller holds the Admin claim but is no longer an admin in the store (stale cookie).
        var harness = new AppHarness(FakeCurrentUser.Admin());
        var onlyAdmin = harness.Users.Add("only@example.com", Roles.Admin);

        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new RemoveUserFromRoleCommand(onlyAdmin, Roles.Admin)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*last admin*");
        harness.Users.Users[onlyAdmin].Roles.Should().Contain(Roles.Admin);
    }

    [Fact]
    public async Task Admin_can_promote_and_demote_another_user()
    {
        var harness = new AppHarness(FakeCurrentUser.Admin());
        var me = harness.Users.Add("me@example.com", Roles.Admin);
        var bob = harness.Users.Add("bob@example.com", Roles.User);
        harness = Rebind(harness, FakeCurrentUser.Admin(me));

        await harness.Dispatcher.Send(new AddUserToRoleCommand(bob, Roles.Admin));
        harness.Users.Users[bob].Roles.Should().Contain(Roles.Admin);

        await harness.Dispatcher.Send(new RemoveUserFromRoleCommand(bob, Roles.Admin));
        harness.Users.Users[bob].Roles.Should().NotContain(Roles.Admin);
    }

    [Fact]
    public async Task Unknown_roles_and_users_are_refused()
    {
        var harness = new AppHarness(FakeCurrentUser.Admin());
        var bob = harness.Users.Add("bob@example.com", Roles.User);

        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new AddUserToRoleCommand(bob, "SuperUser")))
            .Should().ThrowAsync<RequestValidationException>();
        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new AddUserToRoleCommand(Guid.NewGuid(), Roles.Admin)))
            .Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Admin_cannot_lock_themselves_but_can_lock_and_unlock_others()
    {
        var harness = new AppHarness(FakeCurrentUser.Admin());
        var me = harness.Users.Add("me@example.com", Roles.Admin);
        var bob = harness.Users.Add("bob@example.com", Roles.User);
        harness = Rebind(harness, FakeCurrentUser.Admin(me));

        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new LockUserCommand(me)))
            .Should().ThrowAsync<BusinessRuleException>();

        await harness.Dispatcher.Send(new LockUserCommand(bob));
        harness.Users.Users[bob].Locked.Should().BeTrue();
        await harness.Dispatcher.Send(new UnlockUserCommand(bob));
        harness.Users.Users[bob].Locked.Should().BeFalse();
    }

    private static AppHarness Rebind(AppHarness source, FakeCurrentUser user)
    {
        var harness = new AppHarness(user);
        foreach (var (id, value) in source.Users.Users)
        {
            harness.Users.Users[id] = value;
        }

        return harness;
    }
}
