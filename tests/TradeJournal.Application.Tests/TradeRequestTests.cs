using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Settings;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests;

/// <summary>Trade commands and queries through the real pipeline (validation, rules, hide $, versions).</summary>
public sealed class TradeRequestTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    private static readonly TargetRow[] TwoTargets = [new(1, 110m, 50m), new(2, 120m, 50m)];

    private readonly Guid _me = Guid.NewGuid();

    private (AppHarness App, Guid PortfolioId) Setup(bool hide = false, string currency = "USD")
    {
        var app = new AppHarness(FakeCurrentUser.User(_me));
        app.Preferences.Hide[_me] = hide;
        var portfolio = app.Portfolios.Seed(_me, "Main", 25_000m, currency);
        return (app, portfolio.Id);
    }

    private static CreateTradeCommand Planned(Guid portfolioId, IReadOnlyList<TargetRow>? targets = null, decimal? stop = 95m, FirstFillInput? fill = null) =>
        new(portfolioId, " aapl ", TradeDirection.Long, null, 100m, stop, targets ?? TwoTargets, "Breakout", null, 4, fill);

    [Fact]
    public async Task A_planned_long_trade_is_saved_with_its_stop_and_targets()
    {
        var (app, portfolioId) = Setup();

        var id = await app.Dispatcher.Send(Planned(portfolioId));
        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));

        trade.Should().BeEquivalentTo(new
        {
            Symbol = "AAPL",
            Direction = TradeDirection.Long,
            Status = TradeStatus.Planned,
            Style = TradeStyle.Day,
            StyleSetByUser = false,
            PlannedEntryPrice = 100m,
            Setup = "Breakout",
            Rating = 4,
            TargetRows = 3,
        });
        trade.Stops.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Price = 95m, IsInitial = true, IsActive = true });
        trade.Targets.Select(t => (t.Number, t.Price, t.Percent, t.PlannedR)).Should().Equal((1, 110m, 50m, 2m), (2, 120m, 50m, 4m));
        trade.Metrics.HasStop.Should().BeTrue();
        app.Trades.Saves.Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(BadTargets))]
    public async Task Bad_targets_are_refused_and_nothing_is_saved(TargetRow[] targets, string message)
    {
        var (app, portfolioId) = Setup();

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(Planned(portfolioId, targets)))
            .Should().ThrowAsync<RequestValidationException>();

        error.Which.Errors["Targets"].Should().ContainSingle().Which.Should().Be(message);
        app.Trades.Items.Should().BeEmpty();
    }

    public static TheoryData<TargetRow[], string> BadTargets => new()
    {
        { [new(1, 110m, 60m), new(2, 120m, 50m)], "Target %s add up to 110%, which is more than 100%." },
        { [new(1, 110m, null)], "T1 needs both a price and a %." },
        { [new(1, 90m, 50m)], "T1 must be above the entry (100) for a long trade." },
        { [new(4, 130m, 10m)], "This trade can have at most 3 targets." },
    };

    [Fact]
    public async Task A_stop_on_the_wrong_side_is_refused_on_the_stop_field()
    {
        var (app, portfolioId) = Setup();

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(Planned(portfolioId, stop: 105m)))
            .Should().ThrowAsync<RequestValidationException>();

        error.Which.Errors["InitialStop"].Should().ContainSingle().Which.Should().Contain("below the entry");
        app.Trades.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Lowering_the_target_setting_keeps_a_trades_existing_rows()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(Planned(portfolioId, [new(1, 110m, 30m), new(2, 115m, 30m), new(3, 120m, 40m)]));
        app.Settings.Values[AppSettingKeys.TradeTargetCount] = "2";

        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));
        trade.TargetRows.Should().Be(3);
        trade.Targets.Should().HaveCount(3);

        await app.Dispatcher.Send(new SetTradeTargetsCommand(id, [new(1, 111m, 30m), new(2, 115m, 30m), new(3, 120m, 40m)], trade.Version));
        (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Targets[0].Price.Should().Be(111m);
        (await app.Dispatcher.Send(new GetTradeFormOptionsQuery())).TargetCount.Should().Be(2);
    }

    [Fact]
    public async Task Fills_open_and_close_the_trade_with_risk_figures()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(Planned(portfolioId, [], fill: new FirstFillInput(100m, 100m, 0m, T0)));
        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));
        trade.Status.Should().Be(TradeStatus.Open);
        trade.Metrics.Should().BeEquivalentTo(new { InitialRisk = 500m, RiskPercent = 2m, PositionSizePercent = 40m });

        await app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, null, 100m, 110m, 0m, T0.AddHours(2), trade.Version));

        trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));
        trade.Status.Should().Be(TradeStatus.Closed);
        trade.Fills.Should().HaveCount(2);
        trade.Metrics.Should().BeEquivalentTo(new { OpenQuantity = 0m, NetPnl = 1_000m, RMultiple = 2m });
    }

    [Fact]
    public async Task Selling_before_the_first_buy_or_past_the_position_is_refused()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(Planned(portfolioId, fill: new FirstFillInput(100m, 100m, 1m, T0)));
        var version = (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Version;

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, 10m, null, 101m, 0m, T0.AddHours(-1), version)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("A long trade starts with a buy*");
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, 150m, null, 101m, 0m, T0.AddHours(1), version)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("You can't sell more than the 100 shares you hold.");
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(id, FillSide.Buy, null, 50m, 101m, 0m, T0.AddHours(1), version)))
            .Should().ThrowAsync<RequestValidationException>();
        app.Trades.Saves.Should().Be(1);
    }

    [Fact]
    public async Task The_oversell_message_leaves_out_the_share_count_when_amounts_are_hidden()
    {
        var (app, portfolioId) = Setup(hide: true);
        var id = await app.Dispatcher.Send(Planned(portfolioId, fill: new FirstFillInput(100m, 100m, 1m, T0)));
        var version = (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Version;

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, 150m, null, 101m, 0m, T0.AddHours(1), version)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("You can't sell more than you hold.");
    }

    [Fact]
    public async Task Hidden_amounts_are_null_in_every_dto_and_an_edit_without_them_keeps_the_stored_values()
    {
        var (app, portfolioId) = Setup(hide: true);
        var id = await app.Dispatcher.Send(Planned(portfolioId, fill: new FirstFillInput(100m, 100m, 1.5m, T0)));

        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));
        trade.AmountsHidden.Should().BeTrue();
        trade.Fills.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Quantity = (decimal?)null, Fees = (decimal?)null, Price = 100m });
        trade.Metrics.Should().BeEquivalentTo(new
        {
            OpenQuantity = (decimal?)null,
            TotalEntryCost = (decimal?)null,
            GrossPnl = (decimal?)null,
            TotalFees = (decimal?)null,
            NetPnl = (decimal?)null,
            InitialRisk = (decimal?)null,
            RiskPercent = 2m,
            PositionSizePercent = 40m,
        });
        var row = (await app.Dispatcher.Send(new ListMyTradesQuery(new TradeListFilter(null, null, null, null, null, false)))).Items.Should().ContainSingle().Subject;
        row.Metrics.NetPnl.Should().BeNull();
        row.Metrics.OpenQuantity.Should().BeNull();

        await app.Dispatcher.Send(new UpdateFillCommand(id, trade.Fills[0].Id, FillSide.Buy, null, 101m, null, T0, trade.Version));

        var fill = app.Trades.Items.Single().Fills.Single();
        fill.Should().BeEquivalentTo(new { Quantity = 100m, Fees = 1.5m, Price = 101m });
    }

    [Fact]
    public async Task With_hiding_on_an_exit_of_half_the_position_stores_the_right_quantity_without_showing_it()
    {
        var (app, portfolioId) = Setup(hide: true);
        var id = await app.Dispatcher.Send(Planned(portfolioId, fill: new FirstFillInput(150m, 100m, 1m, T0)));
        var version = (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Version;

        await app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, null, 50m, 110m, 1m, T0.AddHours(1), version));

        app.Trades.Items.Single().Fills.Should().ContainSingle(f => f.Side == FillSide.Sell).Which.Quantity.Should().Be(75m);
        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));
        trade.Status.Should().Be(TradeStatus.Open);
        trade.Fills.Should().OnlyContain(f => f.Quantity == null && f.Fees == null);
        trade.Metrics.OpenQuantity.Should().BeNull();
    }

    [Fact]
    public async Task A_stale_version_is_refused_as_changed_somewhere_else()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(Planned(portfolioId));
        var stale = (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Version;
        await app.Dispatcher.Send(new UpdateTradeDetailsCommand(id, null, 100m, "Pullback", null, 3, stale));

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new UpdateTradeDetailsCommand(id, null, 100m, "Other tab", null, 3, stale)))
            .Should().ThrowAsync<ConcurrencyException>().WithMessage(TradeMessages.ChangedElsewhere);
        app.Trades.Items.Single().Setup.Should().Be("Pullback");
    }

    [Theory]
    [InlineData("details")]
    [InlineData("fill")]
    [InlineData("stop")]
    [InlineData("targets")]
    public async Task A_second_tab_is_refused_for_every_kind_of_change(string change)
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(Planned(portfolioId, fill: new FirstFillInput(100m, 100m, 0m, T0)));
        var stale = (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Version;
        await app.Dispatcher.Send(new UpdateTradeDetailsCommand(id, null, 100m, "First tab", null, 3, stale));
        var before = (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Version;
        var fillId = app.Trades.Items.Single().Fills.Single().Id;

        Func<Task> act = change switch
        {
            "details" => () => app.Dispatcher.Send(new UpdateTradeDetailsCommand(id, null, 100m, "Second tab", null, 3, stale)),
            "fill" => () => app.Dispatcher.Send(new UpdateFillCommand(id, fillId, FillSide.Buy, null, 99m, null, T0, stale)),
            "stop" => () => app.Dispatcher.Send(new MoveStopCommand(id, 97m, stale)),
            _ => () => app.Dispatcher.Send(new SetTradeTargetsCommand(id, [new TargetRow(1, 130m, 100m)], stale)),
        };

        await act.Should().ThrowAsync<ConcurrencyException>().WithMessage(TradeMessages.ChangedElsewhere);
        (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Version.Should().Be(before);
    }

    [Fact]
    public async Task Stops_move_and_undo_and_undo_needs_a_move()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(Planned(portfolioId, fill: new FirstFillInput(100m, 100m, 0m, T0)));
        uint Version() => app.Trades.Items.Single().Version;

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new UndoStopMoveCommand(id, Version())))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("There's no stop move to undo.");
        await app.Dispatcher.Send(new MoveStopCommand(id, 98m, Version()));
        (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Metrics.ActiveStop.Should().Be(98m);

        await app.Dispatcher.Send(new UndoStopMoveCommand(id, Version()));
        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));
        trade.Stops.Should().ContainSingle().Which.Price.Should().Be(95m);

        await app.Dispatcher.Send(new SetInitialStopCommand(id, 94m, trade.Version));
        (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Metrics.InitialStop.Should().Be(94m);
    }

    [Fact]
    public async Task Deleting_the_last_exit_reopens_the_trade()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(Planned(portfolioId, fill: new FirstFillInput(100m, 100m, 0m, T0)));
        var exitId = await app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, 100m, null, 110m, 0m, T0.AddHours(1), app.Trades.Items.Single().Version));
        app.Trades.Items.Single().Status.Should().Be(TradeStatus.Closed);

        await app.Dispatcher.Send(new DeleteFillCommand(id, exitId, app.Trades.Items.Single().Version));

        app.Trades.Items.Single().Status.Should().Be(TradeStatus.Open);
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new DeleteFillCommand(id, exitId, app.Trades.Items.Single().Version)))
            .Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Delete_and_restore_a_trade_and_restore_waits_for_its_portfolio()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(Planned(portfolioId));

        await app.Dispatcher.Send(new DeleteTradeCommand(id, app.Trades.Items.Single().Version));
        (await app.Dispatcher.Send(new ListMyTradesQuery(new TradeListFilter(null, null, null, null, null, false)))).Items.Should().BeEmpty();
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new GetMyTradeQuery(id))).Should().ThrowAsync<NotFoundException>();
        (await app.Dispatcher.Send(new ListMyTradesQuery(new TradeListFilter(null, null, null, null, null, true)))).Items.Should().ContainSingle().Which.IsDeleted.Should().BeTrue();

        var portfolio = app.Portfolios.Items.Single();
        await app.Dispatcher.Send(new DeletePortfolioCommand(portfolio.Id, portfolio.Version));
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new RestoreTradeCommand(id)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.RestorePortfolioFirst);

        await app.Dispatcher.Send(new RestorePortfolioCommand(portfolio.Id));
        await app.Dispatcher.Send(new RestoreTradeCommand(id));
        app.Trades.Items.Single().IsDeleted.Should().BeFalse();
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new RestoreTradeCommand(id)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.NotDeleted);
    }

    [Fact]
    public async Task A_portfolio_with_trades_keeps_its_currency_and_cant_be_deleted_while_a_trade_is_active()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(Planned(portfolioId));
        var portfolio = app.Portfolios.Items.Single();

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new UpdatePortfolioCommand(portfolio.Id, "Main", "EUR", 25_000m, portfolio.Version)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.CurrencyLocked);
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new DeletePortfolioCommand(portfolio.Id, portfolio.Version)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.PortfolioHasTrades);

        await app.Dispatcher.Send(new UpdatePortfolioCommand(portfolio.Id, "Main account", "USD", 30_000m, portfolio.Version));
        await app.Dispatcher.Send(new DeleteTradeCommand(id, app.Trades.Items.Single().Version));

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new UpdatePortfolioCommand(portfolio.Id, "Main account", "EUR", 30_000m, portfolio.Version)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.CurrencyLocked);
        await app.Dispatcher.Send(new DeletePortfolioCommand(portfolio.Id, portfolio.Version));
        portfolio.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Fees_must_fit_the_portfolio_currency()
    {
        var (app, portfolioId) = Setup(currency: "JPY");

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(Planned(portfolioId, fill: new FirstFillInput(100m, 100m, 1.5m, T0))))
            .Should().ThrowAsync<RequestValidationException>();

        error.Which.Errors.Should().ContainKey("FirstFill.Fees");
        app.Trades.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task A_fill_in_the_future_is_refused()
    {
        var (app, portfolioId) = Setup();

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(Planned(portfolioId, fill: new FirstFillInput(100m, 100m, 0m, app.Clock.UtcNow.AddHours(1)))))
            .Should().ThrowAsync<RequestValidationException>();

        error.Which.Errors["FirstFill.ExecutedAtUtc"].Should().ContainSingle().Which.Should().Be("The fill time can't be in the future.");
    }

    [Theory]
    [InlineData("", "Symbol is required.")]
    [InlineData("AAPL$", "Symbol can only have letters, digits, '.' and '-'.")]
    [InlineData("ABCDEFGHIJKLM", "Symbol can't be longer than 12 characters.")]
    public async Task Bad_symbols_are_refused(string symbol, string message)
    {
        var (app, portfolioId) = Setup();

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(Planned(portfolioId) with { Symbol = symbol }))
            .Should().ThrowAsync<RequestValidationException>();

        error.Which.Errors["Symbol"].Should().Contain(message);
    }

    [Fact]
    public async Task The_form_options_list_only_active_portfolios_and_the_preview_gives_risk_and_size()
    {
        var (app, portfolioId) = Setup(hide: true);
        app.Portfolios.Seed(_me, "Old", deleted: true);

        var options = await app.Dispatcher.Send(new GetTradeFormOptionsQuery());
        options.Portfolios.Should().ContainSingle().Which.Id.Should().Be(portfolioId);
        options.TargetCount.Should().Be(3);
        options.AmountsHidden.Should().BeTrue();

        var preview = await app.Dispatcher.Send(new PreviewTradeQuery(portfolioId, 100m, 95m, [new(1, 110m, 50m), new(2, -1m, 50m)], 100m, 100m));
        preview.Should().BeEquivalentTo(new { RiskPercent = 2m, PositionSizePercent = 40m });
        preview.Targets.Should().ContainSingle().Which.PlannedR.Should().Be(2m);
    }

    [Fact]
    public async Task The_list_filters_by_status_and_symbol_and_pages()
    {
        var (app, portfolioId) = Setup();
        for (var i = 0; i < 3; i++)
        {
            await app.Dispatcher.Send(Planned(portfolioId) with { Symbol = $"MSF{i}" });
        }

        await app.Dispatcher.Send(Planned(portfolioId, fill: new FirstFillInput(10m, 100m, 0m, T0)));

        var open = await app.Dispatcher.Send(new ListMyTradesQuery(new TradeListFilter(null, TradeStatus.Open, null, null, null, false)));
        open.Items.Should().ContainSingle().Which.Symbol.Should().Be("AAPL");
        var page = await app.Dispatcher.Send(new ListMyTradesQuery(new TradeListFilter(portfolioId, null, "msf", null, null, false), 1, 2));
        page.TotalCount.Should().Be(3);
        page.Items.Should().ContainSingle();
    }
}
