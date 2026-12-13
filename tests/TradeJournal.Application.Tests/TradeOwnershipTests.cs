using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests;

/// <summary>Acceptance criterion 16: another user, an admin included, can't reach a trade by any request.</summary>
public sealed class TradeOwnershipTests
{
    public static TheoryData<string> Callers => new() { "user", "admin" };

    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Another_user_cant_list_read_change_delete_or_restore_a_trade(string caller)
    {
        var ownerId = Guid.NewGuid();
        var intruder = caller == "admin" ? FakeCurrentUser.Admin() : FakeCurrentUser.User();
        var app = new AppHarness(intruder);
        var portfolio = app.Portfolios.Seed(ownerId);
        var trade = new Trade(ownerId, portfolio.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(100m), null, null, null, T0);
        var fill = trade.AddFill(FillSide.Buy, Quantity.Create(10m), Price.Create(100m), 0m, T0, T0);
        trade.SetInitialStop(Price.Create(95m), T0);
        app.Trades.Seed(trade);
        var deleted = new Trade(ownerId, portfolio.Id, Symbol.Create("MSFT"), TradeDirection.Long, null, null, null, null, null, T0);
        deleted.Delete(ownerId, T0);
        app.Trades.Seed(deleted);
        var v = trade.Version;

        (await app.Dispatcher.Send(new ListMyTradesQuery(new TradeListFilter(null, null, null, null, null, true)))).Items.Should().BeEmpty();

        var attempts = new Func<Task>[]
        {
            () => app.Dispatcher.Send(new GetMyTradeQuery(trade.Id)),
            () => app.Dispatcher.Send(new UpdateTradeDetailsCommand(trade.Id, TradeStyle.Swing, 100m, "x", null, null, v)),
            () => app.Dispatcher.Send(new SetTradeTargetsCommand(trade.Id, [new(1, 110m, 50m)], v)),
            () => app.Dispatcher.Send(new AddFillCommand(trade.Id, FillSide.Sell, 5m, null, 101m, 0m, T0.AddHours(1), v)),
            () => app.Dispatcher.Send(new UpdateFillCommand(trade.Id, fill.Id, FillSide.Buy, 5m, 101m, 0m, T0, v)),
            () => app.Dispatcher.Send(new DeleteFillCommand(trade.Id, fill.Id, v)),
            () => app.Dispatcher.Send(new SetInitialStopCommand(trade.Id, 90m, v)),
            () => app.Dispatcher.Send(new MoveStopCommand(trade.Id, 98m, v)),
            () => app.Dispatcher.Send(new UndoStopMoveCommand(trade.Id, v)),
            () => app.Dispatcher.Send(new DeleteTradeCommand(trade.Id, v)),
            () => app.Dispatcher.Send(new RestoreTradeCommand(deleted.Id)),
        };
        foreach (var attempt in attempts)
        {
            await attempt.Should().ThrowAsync<NotFoundException>();
        }

        app.Trades.Saves.Should().Be(0);
        trade.Fills.Should().ContainSingle();
        trade.IsDeleted.Should().BeFalse();
        deleted.IsDeleted.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Nobody_can_create_a_trade_in_someone_elses_portfolio(string caller)
    {
        var intruder = caller == "admin" ? FakeCurrentUser.Admin() : FakeCurrentUser.User();
        var app = new AppHarness(intruder);
        var portfolio = app.Portfolios.Seed(Guid.NewGuid());

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new CreateTradeCommand(
                portfolio.Id, "AAPL", TradeDirection.Long, null, 100m, null, [], null, null, null, null)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.ChoosePortfolio);
        app.Trades.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused()
    {
        var app = new AppHarness(FakeCurrentUser.Anonymous);

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new ListMyTradesQuery(new TradeListFilter(null, null, null, null, null, false))))
            .Should().ThrowAsync<ForbiddenException>();
    }
}
