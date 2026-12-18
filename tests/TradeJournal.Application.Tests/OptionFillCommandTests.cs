using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests;

/// <summary>
/// Options plan task 8: fills with reasons and Close as expired, with messages, hidden numbers, ownership and versions
/// (criteria 3 to 7, 12, 17, 18).
/// </summary>
public sealed class OptionFillCommandTests
{
    private static readonly DateOnly Expiry = new(2027, 1, 15);

    /// <summary>2026-12-14 10:00 in New York.</summary>
    private static readonly DateTimeOffset T0 = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);

    /// <summary>2027-01-15 16:00 in New York.</summary>
    private static readonly DateTimeOffset ExpiryClose = new(2027, 1, 15, 21, 0, 0, TimeSpan.Zero);

    private readonly Guid _me = Guid.NewGuid();

    private (AppHarness App, Guid PortfolioId) Setup(bool hide = false)
    {
        var app = new AppHarness(FakeCurrentUser.User(_me));
        app.Preferences.Hide[_me] = hide;
        app.Clock.UtcNow = T0.AddHours(1);
        var portfolio = app.Portfolios.Seed(_me, "Main", 25_000m);
        return (app, portfolio.Id);
    }

    private static Task<Guid> CreateLongCall(AppHarness app, Guid portfolioId, decimal contracts = 2m) =>
        app.Dispatcher.Send(new CreateTradeCommand(
            portfolioId, "AAPL", TradeDirection.Long, null, 5m, 3m, [new(1, 8m, 50m), new(2, 10m, 50m)], null, null, null,
            new FirstFillInput(contracts, 5m, 0m, T0), InstrumentType.Option, new OptionContractInput(OptionType.Call, 200m, Expiry)));

    private static Task<Guid> CreateShortPut(AppHarness app, Guid portfolioId) =>
        app.Dispatcher.Send(new CreateTradeCommand(
            portfolioId, "SPY", TradeDirection.Short, null, null, 8m, [], null, null, null,
            new FirstFillInput(1m, 4m, 0m, T0), InstrumentType.Option, new OptionContractInput(OptionType.Put, 500m, Expiry)));

    private static uint Version(AppHarness app, Guid id) => app.Trades.Items.Single(t => t.Id == id).Version;

    [Fact]
    public async Task Criterion_3_sell_1_at_8_then_exit_100_percent_at_10()
    {
        var (app, portfolioId) = Setup();
        var id = await CreateLongCall(app, portfolioId);

        await app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, 1m, null, 8m, 0m, T0.AddMinutes(10), Version(app, id)));
        var closeId = await app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, null, 100m, 10m, 0m, T0.AddMinutes(20), Version(app, id)));

        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));
        trade.Fills.Single(f => f.Id == closeId).Quantity.Should().Be(1m);
        trade.Status.Should().Be(TradeStatus.Closed);
        trade.Metrics.Should().BeEquivalentTo(new
        {
            AverageExit = (decimal?)9m,
            GrossPnl = (decimal?)800m,
            NetPnl = (decimal?)800m,
            PnlPercent = (decimal?)80m,
            AccountPercent = (decimal?)3.2m,
            RMultiple = (decimal?)2m,
        });
    }

    [Fact]
    public async Task Criterion_4_fractional_contracts_are_refused_and_exits_by_percent_round_down()
    {
        var (app, portfolioId) = Setup();
        var three = await CreateLongCall(app, portfolioId, 3m);
        var one = await CreateLongCall(app, portfolioId, 1m);

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(three, FillSide.Buy, 1.5m, null, 5m, 0m, T0.AddMinutes(5), Version(app, three))))
            .Should().ThrowAsync<RequestValidationException>();
        error.Which.Errors["Quantity"].Should().Equal("Contracts must be a whole number.");

        var half = await app.Dispatcher.Send(new AddFillCommand(three, FillSide.Sell, null, 50m, 6m, 0m, T0.AddMinutes(5), Version(app, three)));
        app.Trades.Items.Single(t => t.Id == three).Fills.Single(f => f.Id == half).Quantity.Should().Be(1m);

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(one, FillSide.Sell, null, 50m, 6m, 0m, T0.AddMinutes(5), Version(app, one))))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("That's less than one contract.");
        app.Trades.Items.Single(t => t.Id == one).Fills.Should().ContainSingle();
    }

    [Fact]
    public async Task Editing_an_option_fill_to_a_fraction_is_refused_on_the_quantity()
    {
        var (app, portfolioId) = Setup();
        var id = await CreateLongCall(app, portfolioId);
        var fillId = app.Trades.Items.Single().Fills.Single().Id;

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(new UpdateFillCommand(id, fillId, FillSide.Buy, 2.5m, 5m, 0m, T0, Version(app, id))))
            .Should().ThrowAsync<RequestValidationException>();

        error.Which.Errors["Quantity"].Should().Equal("Contracts must be a whole number.");
    }

    [Fact]
    public async Task Criterion_5_close_as_expired_buys_back_a_short_put_at_zero_for_its_full_premium()
    {
        var (app, portfolioId) = Setup();
        var id = await CreateShortPut(app, portfolioId);
        app.Clock.UtcNow = new DateTimeOffset(2027, 1, 15, 14, 0, 0, TimeSpan.Zero);

        var fillId = await app.Dispatcher.Send(new CloseAsExpiredCommand(id, Version(app, id)));

        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));
        trade.Status.Should().Be(TradeStatus.Closed);
        trade.Fills.Single(f => f.Id == fillId).Should().BeEquivalentTo(new
        {
            Side = FillSide.Buy,
            Quantity = (decimal?)1m,
            Price = 0m,
            Fees = (decimal?)0m,
            Reason = FillReason.Expired,
            ExecutedAtUtc = ExpiryClose,
        });
        trade.Metrics.Should().BeEquivalentTo(new { NetPnl = (decimal?)400m, RMultiple = (decimal?)1m });
        trade.CanCloseAsExpired.Should().BeFalse("it's closed now");
    }

    [Fact]
    public async Task Close_as_expired_needs_no_quantity_while_amounts_are_hidden()
    {
        var (app, portfolioId) = Setup(hide: true);
        var id = await CreateLongCall(app, portfolioId);
        app.Clock.UtcNow = new DateTimeOffset(2027, 1, 20, 14, 0, 0, TimeSpan.Zero);

        await app.Dispatcher.Send(new CloseAsExpiredCommand(id, Version(app, id)));

        app.Trades.Items.Single().Fills.Should().Contain(f => f.Reason == FillReason.Expired && f.Quantity == 2m);
        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));
        trade.Fills.Should().OnlyContain(f => f.Quantity == null && f.Fees == null);
        trade.Metrics.PnlPercent.Should().Be(-100m);
        trade.Metrics.RMultiple.Should().Be(-2.5m);
    }

    [Fact]
    public async Task Criterion_6_early_expiry_a_fill_after_expiration_and_an_entry_after_an_expiry_are_refused()
    {
        var (app, portfolioId) = Setup();
        var id = await CreateShortPut(app, portfolioId);
        var saves = app.Trades.Saves;

        app.Clock.UtcNow = new DateTimeOffset(2027, 1, 14, 20, 0, 0, TimeSpan.Zero);
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new CloseAsExpiredCommand(id, Version(app, id))))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("This option hasn't expired yet.");

        app.Clock.UtcNow = new DateTimeOffset(2027, 1, 20, 14, 0, 0, TimeSpan.Zero);
        var newYorkJan16 = new DateTimeOffset(2027, 1, 16, 10, 0, 0, TimeSpan.FromHours(-5));
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(id, FillSide.Buy, 1m, null, 1m, 0m, newYorkJan16, Version(app, id))))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("This option expired on 15 Jan 2027.");
        app.Trades.Saves.Should().Be(saves);

        await app.Dispatcher.Send(new CloseAsExpiredCommand(id, Version(app, id)));
        saves = app.Trades.Saves;
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, 1m, null, 3m, 0m, ExpiryClose.AddMinutes(30), Version(app, id))))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("This option expired worthless*");
        app.Trades.Saves.Should().Be(saves);
        app.Trades.Items.Single().Fills.Should().HaveCount(2);
    }

    [Fact]
    public async Task Criterion_7_exercise_on_a_long_call_closes_it_and_wrong_reasons_are_refused()
    {
        var (app, portfolioId) = Setup();
        var call = await CreateLongCall(app, portfolioId);
        var put = await CreateShortPut(app, portfolioId);
        var stock = await app.Dispatcher.Send(new CreateTradeCommand(portfolioId, "MSFT", TradeDirection.Long, null, null, null, [], null, null, null,
            new FirstFillInput(10m, 100m, 0m, T0)));

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(call, FillSide.Sell, 2m, null, 12m, 0m, T0.AddMinutes(30), Version(app, call), FillReason.Assigned)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.AssignmentShortOnly);
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(put, FillSide.Buy, 1m, null, 12m, 0m, T0.AddMinutes(30), Version(app, put), FillReason.Exercised)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.ExerciseLongOnly);
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(stock, FillSide.Sell, 10m, null, 110m, 0m, T0.AddMinutes(30), Version(app, stock), FillReason.Exercised)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("Expired, exercised and assigned are only for options.");
        (await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(call, FillSide.Sell, 2m, null, 1m, 0m, T0.AddMinutes(30), Version(app, call), FillReason.Expired)))
            .Should().ThrowAsync<RequestValidationException>()).Which.Errors["Reason"].Should().Equal(TradeMessages.UseCloseAsExpired);

        await app.Dispatcher.Send(new AddFillCommand(call, FillSide.Sell, 2m, null, 12m, 1m, T0.AddMinutes(30), Version(app, call), FillReason.Exercised));

        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(call));
        trade.Status.Should().Be(TradeStatus.Closed);
        trade.Fills.Should().Contain(f => f.Reason == FillReason.Exercised && f.Price == 12m);
        trade.Metrics.NetPnl.Should().Be(1_399m);
    }

    [Fact]
    public async Task Assignment_on_a_short_put_and_editing_a_reason()
    {
        var (app, portfolioId) = Setup();
        var put = await CreateShortPut(app, portfolioId);

        var exitId = await app.Dispatcher.Send(new AddFillCommand(put, FillSide.Buy, null, 100m, 7m, 0m, T0.AddMinutes(40), Version(app, put), FillReason.Assigned));
        app.Trades.Items.Single().Status.Should().Be(TradeStatus.Closed);

        await app.Dispatcher.Send(new UpdateFillCommand(put, exitId, FillSide.Buy, null, 7m, null, T0.AddMinutes(40), Version(app, put), FillReason.Trade));
        app.Trades.Items.Single().Fills.Single(f => f.Id == exitId).Reason.Should().Be(FillReason.Trade);
    }

    [Theory]
    [InlineData(false, "You can't sell more than the 2 contracts you hold.")]
    [InlineData(true, "You can't sell more than you hold.")]
    public async Task Criterion_12_the_oversell_message_says_contracts_and_drops_the_number_while_hidden(bool hide, string message)
    {
        var (app, portfolioId) = Setup(hide);
        var id = await CreateLongCall(app, portfolioId);

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, 3m, null, 6m, 0m, T0.AddMinutes(5), Version(app, id))))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(message);
    }

    [Fact]
    public async Task Criterion_12_editing_an_option_fill_while_hidden_keeps_its_contracts_and_fees()
    {
        var (app, portfolioId) = Setup(hide: true);
        var id = await app.Dispatcher.Send(new CreateTradeCommand(
            portfolioId, "AAPL", TradeDirection.Long, null, null, null, [], null, null, null,
            new FirstFillInput(3m, 5m, 1.95m, T0), InstrumentType.Option, new OptionContractInput(OptionType.Call, 200m, Expiry)));
        var fillId = app.Trades.Items.Single().Fills.Single().Id;

        await app.Dispatcher.Send(new UpdateFillCommand(id, fillId, FillSide.Buy, null, 5.1m, null, T0, Version(app, id)));

        app.Trades.Items.Single().Fills.Single().Should().BeEquivalentTo(new { Quantity = 3m, Fees = 1.95m, Price = 5.1m });
    }

    [Fact]
    public async Task Criterion_18_close_as_expired_from_a_second_tab_is_refused()
    {
        var (app, portfolioId) = Setup();
        var id = await CreateShortPut(app, portfolioId);
        var stale = Version(app, id);
        app.Clock.UtcNow = new DateTimeOffset(2027, 1, 16, 14, 0, 0, TimeSpan.Zero);
        await app.Dispatcher.Send(new CloseAsExpiredCommand(id, stale));
        var saves = app.Trades.Saves;

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new CloseAsExpiredCommand(id, stale)))
            .Should().ThrowAsync<ConcurrencyException>().WithMessage(TradeMessages.ChangedElsewhere);
        app.Trades.Saves.Should().Be(saves);
        app.Trades.Items.Single().Fills.Should().HaveCount(2);
    }

    public static TheoryData<string> Callers => new() { "user", "admin" };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Criterion_17_another_user_or_an_admin_cant_reach_an_option_trade(string caller)
    {
        var ownerId = Guid.NewGuid();
        var app = new AppHarness(caller == "admin" ? FakeCurrentUser.Admin() : FakeCurrentUser.User());
        app.Clock.UtcNow = new DateTimeOffset(2027, 1, 20, 14, 0, 0, TimeSpan.Zero);
        var portfolio = app.Portfolios.Seed(ownerId);
        var contract = new OptionContract(OptionType.Call, Strike.Create(200m), OptionExpiration.FromStored(Expiry), ContractMultiplier.Create(100));
        var planned = app.Trades.Seed(new Trade(ownerId, portfolio.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(5m), null, null, null, T0,
            InstrumentType.Option, contract));
        var open = new Trade(ownerId, portfolio.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(5m), null, null, null, T0, InstrumentType.Option, contract);
        open.AddFill(FillSide.Buy, Quantity.Create(2), Price.Create(5m), 0m, T0, T0);
        app.Trades.Seed(open);
        var deleted = new Trade(ownerId, portfolio.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, null, null, null, null, T0, InstrumentType.Option, contract);
        deleted.Delete(ownerId, T0);
        app.Trades.Seed(deleted);
        var newContract = new OptionContractInput(OptionType.Put, 210m, Expiry);

        (await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter(Instrument: InstrumentType.Option, IncludeDeleted: true)))).Items.Should().BeEmpty();
        var attempts = new Func<Task>[]
        {
            () => app.Dispatcher.Send(new GetMyTradeQuery(open.Id)),
            () => app.Dispatcher.Send(new UpdateOptionContractCommand(planned.Id, newContract, planned.Version)),
            () => app.Dispatcher.Send(new AddFillCommand(open.Id, FillSide.Sell, 1m, null, 6m, 0m, T0.AddHours(1), open.Version, FillReason.Exercised)),
            () => app.Dispatcher.Send(new CloseAsExpiredCommand(open.Id, open.Version)),
            () => app.Dispatcher.Send(new DeleteTradeCommand(open.Id, open.Version)),
            () => app.Dispatcher.Send(new RestoreTradeCommand(deleted.Id)),
        };
        foreach (var attempt in attempts)
        {
            await attempt.Should().ThrowAsync<NotFoundException>();
        }

        app.Trades.Saves.Should().Be(0);
        planned.OptionType.Should().Be(OptionType.Call);
        open.Fills.Should().ContainSingle();
        open.IsDeleted.Should().BeFalse();
        deleted.IsDeleted.Should().BeTrue();
    }

    // D1 (factory job 001-options-expiry-late-fill): Close as expired after a fill dated after 4:00 PM New York.

    private static DateTimeOffset NewYork(int day, int hour, int minute = 0) =>
        new DateTimeOffset(2027, 1, day, hour, minute, 0, TimeSpan.FromHours(-5)).ToUniversalTime();

    [Fact]
    public async Task D1_criterion_6_close_as_expired_at_2359_new_york_the_day_before_is_refused_and_nothing_is_saved()
    {
        var (app, portfolioId) = Setup();
        var id = await CreateLongCall(app, portfolioId);
        var saves = app.Trades.Saves;
        var version = Version(app, id);

        // 2027-01-15 04:59 UTC is 2027-01-14 23:59 in New York.
        app.Clock.UtcNow = new DateTimeOffset(2027, 1, 15, 4, 59, 0, TimeSpan.Zero);
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new CloseAsExpiredCommand(id, version)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("This option hasn't expired yet.");

        app.Trades.Saves.Should().Be(saves);
        Version(app, id).Should().Be(version);
        var trade = app.Trades.Items.Single(t => t.Id == id);
        trade.Status.Should().Be(TradeStatus.Open);
        trade.Fills.Should().ContainSingle();
    }

    [Fact]
    public async Task D1_criterion_7_close_as_expired_after_a_late_scale_in_closes_the_trade_at_the_last_fill_time()
    {
        var (app, portfolioId) = Setup();
        app.Clock.UtcNow = NewYork(15, 19);
        var id = await app.Dispatcher.Send(new CreateTradeCommand(
            portfolioId, "AAPL", TradeDirection.Long, null, 5m, 3m, [], null, null, null,
            new FirstFillInput(1m, 5m, 0m, NewYork(14, 10)), InstrumentType.Option, new OptionContractInput(OptionType.Call, 200m, Expiry)));
        await app.Dispatcher.Send(new AddFillCommand(id, FillSide.Buy, 1m, null, 4m, 0m, NewYork(15, 17, 30), Version(app, id)));

        var fillId = await app.Dispatcher.Send(new CloseAsExpiredCommand(id, Version(app, id)));

        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));
        trade.Status.Should().Be(TradeStatus.Closed);
        trade.CanCloseAsExpired.Should().BeFalse();
        trade.Fills.Single(f => f.Id == fillId).Should().BeEquivalentTo(new
        {
            Side = FillSide.Sell,
            Quantity = (decimal?)2m,
            Price = 0m,
            Fees = (decimal?)0m,
            Reason = FillReason.Expired,
            ExecutedAtUtc = NewYork(15, 17, 30),
        });
        trade.Fills[^1].Id.Should().Be(fillId);
    }
}
