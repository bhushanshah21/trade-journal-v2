using System.Reflection;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Authorization;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Settings;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Users;
using TradeJournal.Domain.Users;

namespace TradeJournal.Application.Tests;

/// <summary>Acceptance criterion 9: every admin command and query refuses non-admins before doing anything.</summary>
public sealed class AuthorizationTests
{
    public static TheoryData<string> AdminRequestNames => new(AdminRequests().Keys);

    private static Dictionary<string, object> AdminRequests() => new()
    {
        [nameof(SetTradeTargetCountCommand)] = new SetTradeTargetCountCommand(5),
        [nameof(AddUserToRoleCommand)] = new AddUserToRoleCommand(Guid.NewGuid(), Roles.Admin),
        [nameof(RemoveUserFromRoleCommand)] = new RemoveUserFromRoleCommand(Guid.NewGuid(), Roles.Admin),
        [nameof(LockUserCommand)] = new LockUserCommand(Guid.NewGuid()),
        [nameof(UnlockUserCommand)] = new UnlockUserCommand(Guid.NewGuid()),
        [nameof(ListUsersQuery)] = new ListUsersQuery(),
        [nameof(GetAuditEntriesQuery)] = new GetAuditEntriesQuery(new AuditEntryFilter()),
        [nameof(GetAuditEntryQuery)] = new GetAuditEntryQuery(1),
        [nameof(GetAuditEntityTypesQuery)] = new GetAuditEntityTypesQuery(),
    };

    [Fact]
    public void Every_admin_request_is_marked_admin_only_and_listed_here()
    {
        var marked = typeof(DependencyInjection).Assembly.GetTypes()
            .Where(t => t.GetCustomAttributes<RequiresRoleAttribute>().Any(a => a.Role == Roles.Admin))
            .Select(t => t.Name);

        marked.Should().BeEquivalentTo(AdminRequests().Keys);
    }

    [Theory]
    [MemberData(nameof(AdminRequestNames))]
    public async Task Non_admin_is_forbidden_and_no_handler_runs(string requestName)
    {
        var harness = new AppHarness(FakeCurrentUser.User());
        harness.Audit.Entries.Add(Domain.Auditing.AuditEntry.Create(DateTimeOffset.UtcNow, Domain.Auditing.AuditAction.Login, "Authentication", null, null, null, null, null, null, null, null));

        await FluentActions.Awaiting(() => Send(harness.Dispatcher, AdminRequests()[requestName]))
            .Should().ThrowAsync<ForbiddenException>();

        harness.Users.Calls.Should().Be(0);
        harness.Audit.Calls.Should().Be(0);
        harness.Settings.Values.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(AdminRequestNames))]
    public async Task Anonymous_is_forbidden(string requestName)
    {
        var harness = new AppHarness(FakeCurrentUser.Anonymous);

        await FluentActions.Awaiting(() => Send(harness.Dispatcher, AdminRequests()[requestName]))
            .Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Anonymous_cannot_read_or_change_preferences()
    {
        var harness = new AppHarness(FakeCurrentUser.Anonymous);

        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new GetMyPreferencesQuery())).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new SetHideDollarAmountsCommand(true))).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new GetTradeTargetCountQuery())).Should().ThrowAsync<ForbiddenException>();
        harness.Preferences.Hide.Should().BeEmpty();
    }

    [Fact]
    public async Task Authorization_runs_before_validation()
    {
        var harness = new AppHarness(FakeCurrentUser.User());

        // 0 is invalid, but a non-admin must learn nothing beyond "forbidden".
        await FluentActions.Awaiting(() => harness.Dispatcher.Send(new SetTradeTargetCountCommand(0)))
            .Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Admin_can_run_admin_requests()
    {
        var harness = new AppHarness(FakeCurrentUser.Admin());

        await harness.Dispatcher.Send(new SetTradeTargetCountCommand(4));
        (await harness.Dispatcher.Send(new ListUsersQuery())).Should().BeEmpty();
        harness.Settings.Values.Should().ContainKey("TradeTargetCount");
    }

    // Dispatches an IRequest<T> whose T is only known at runtime.
    private static Task Send(IDispatcher dispatcher, object request)
    {
        var responseType = request.GetType().GetInterfaces()
            .Single(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>))
            .GetGenericArguments()[0];
        var method = typeof(IDispatcher).GetMethod(nameof(IDispatcher.Send))!.MakeGenericMethod(responseType);
        return (Task)method.Invoke(dispatcher, [request, CancellationToken.None])!;
    }
}
