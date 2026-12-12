using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Tests.Support;

namespace TradeJournal.Application.Tests;

/// <summary>Acceptance criterion 6: another user, an admin included, can't reach a portfolio by any request.</summary>
public sealed class PortfolioOwnershipTests
{
    public static TheoryData<string> Callers => new() { "user", "admin" };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Another_user_cant_list_get_update_delete_or_restore_it(string caller)
    {
        var ownerId = Guid.NewGuid();
        var intruder = caller == "admin" ? FakeCurrentUser.Admin() : FakeCurrentUser.User();
        var app = new AppHarness(intruder);
        var active = app.Portfolios.Seed(ownerId, "Main", 25_000m);
        var deleted = app.Portfolios.Seed(ownerId, "Old", deleted: true);

        (await app.Dispatcher.Send(new ListMyPortfoliosQuery(IncludeDeleted: true))).Should().BeEmpty();

        var attempts = new Func<Task>[]
        {
            () => app.Dispatcher.Send(new GetMyPortfolioQuery(active.Id)),
            () => app.Dispatcher.Send(new UpdatePortfolioCommand(active.Id, "Mine now", "USD", 1m, active.Version)),
            () => app.Dispatcher.Send(new DeletePortfolioCommand(active.Id, active.Version)),
            () => app.Dispatcher.Send(new RestorePortfolioCommand(deleted.Id)),
        };
        foreach (var attempt in attempts)
        {
            await attempt.Should().ThrowAsync<NotFoundException>();
        }

        active.Should().BeEquivalentTo(new { Name = "Main", StartingBalance = 25_000m, IsDeleted = false });
        deleted.IsDeleted.Should().BeTrue();
        app.Portfolios.Saves.Should().Be(0);
    }

    [Fact]
    public void Portfolio_requests_carry_no_owner_id()
    {
        var requestTypes = typeof(DependencyInjection).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(IPortfolioRepository).Namespace
                && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)));

        requestTypes.Should().NotBeEmpty();
        requestTypes.SelectMany(t => t.GetProperties()).Select(p => p.Name)
            .Should().NotContain(n => n.Contains("Owner", StringComparison.OrdinalIgnoreCase) || n.Contains("UserId", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void No_portfolio_request_is_admin_only()
    {
        typeof(CreatePortfolioCommand).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(IPortfolioRepository).Namespace)
            .Should().NotContain(t => t.GetCustomAttributes(typeof(Authorization.RequiresRoleAttribute), true).Length > 0);
    }
}
