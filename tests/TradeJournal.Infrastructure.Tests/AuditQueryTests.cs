using TradeJournal.Application.Auditing;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Acceptance criterion 10: filters by user, action, entity type and date range, newest first, paged.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AuditQueryTests(PostgresFixture fixture)
{
    private static readonly Guid Alice = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Bob = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset T0 = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Filters_page_and_sort_newest_first()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await SeedRowsAsync(host);
        var admin = await host.CreateAdminAsync("admin@example.com");
        await using var scope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin));
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        async Task<PagedResult<AuditEntryDto>> Query(AuditEntryFilter filter, int page = 0, int size = 50) =>
            await dispatcher.Send(new GetAuditEntriesQuery(filter, page, size));

        var aliceOnly = new AuditEntryFilter(UserId: Alice, FromUtc: T0.AddDays(-1), ToUtc: T0.AddDays(30));
        var byUser = await Query(aliceOnly);
        byUser.Items.Should().HaveCount(6).And.OnlyContain(e => e.UserId == Alice);
        byUser.Items.Select(e => e.OccurredAtUtc).Should().BeInDescendingOrder();

        var byAction = await Query(new AuditEntryFilter(Action: AuditAction.LoginFailed, FromUtc: T0.AddDays(-1), ToUtc: T0.AddDays(30)));
        byAction.Items.Should().HaveCount(2).And.OnlyContain(e => e.Action == AuditAction.LoginFailed);

        var byType = await Query(new AuditEntryFilter(EntityType: "Widget"));
        byType.Items.Should().HaveCount(4).And.OnlyContain(e => e.EntityType == "Widget");

        var byRange = await Query(new AuditEntryFilter(FromUtc: T0.AddDays(2), ToUtc: T0.AddDays(4)));
        byRange.Items.Select(e => e.OccurredAtUtc).Should().Equal(T0.AddDays(4), T0.AddDays(3), T0.AddDays(2));

        var page0 = await Query(aliceOnly, page: 0, size: 4);
        var page1 = await Query(aliceOnly, page: 1, size: 4);
        page0.TotalCount.Should().Be(6);
        page0.Items.Should().HaveCount(4);
        page1.Items.Should().HaveCount(2);
        page0.Items.Concat(page1.Items).Select(e => e.Id).Should().Equal(byUser.Items.Select(e => e.Id));
        page0.Items[0].OccurredAtUtc.Should().Be(T0.AddDays(10));
    }

    [Fact]
    public async Task Non_admin_is_refused_the_audit_queries()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var user = await host.CreateUserAsync("user@example.com", "Passw0rd!x", Roles.User);
        await using var scope = host.Scope(TestHost.Principal(user.Id, user.Email!, Roles.User));
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        await FluentActions.Awaiting(() => dispatcher.Send(new GetAuditEntriesQuery(new AuditEntryFilter())))
            .Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => dispatcher.Send(new GetAuditEntryQuery(1)))
            .Should().ThrowAsync<ForbiddenException>();
    }

    private static async Task SeedRowsAsync(TestHost host)
    {
        await using var context = host.RawContext();
        for (var i = 0; i <= 10; i++)
        {
            var user = i % 2 == 0 ? Alice : Bob;
            var action = i switch
            {
                1 or 7 => AuditAction.LoginFailed,
                _ when i % 3 == 0 => AuditAction.Update,
                _ => AuditAction.Create,
            };
            var type = i < 4 ? "Widget" : "Gadget";
            context.AuditEntries.Add(AuditEntry.Create(T0.AddDays(i), action, type, i.ToString(System.Globalization.CultureInfo.InvariantCulture), user, user == Alice ? "alice" : "bob", null, "{}", user, "c", null));
        }

        await context.SaveChangesAsync();
    }
}
