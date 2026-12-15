using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests;

/// <summary>
/// Options plan task 7: creating option trades and changing their contract, with validation on the right field
/// (criteria 1, 4, 8, 9, 11, 18).
/// </summary>
public sealed class OptionCommandTests
{
    private static readonly DateOnly Expiry = new(2027, 1, 15);

    private static readonly OptionContractInput Call200 = new(OptionType.Call, 200m, Expiry, 100);

    private readonly Guid _me = Guid.NewGuid();

    private (AppHarness App, Guid PortfolioId) Setup()
    {
        var app = new AppHarness(FakeCurrentUser.User(_me));
        var portfolio = app.Portfolios.Seed(_me, "Main", 25_000m);
        return (app, portfolio.Id);
    }

    /// <summary>The long call of criterion 1: planned premium 5.00, stop 3.00, T1 8.00 50% and T2 10.00 50%.</summary>
    private static CreateTradeCommand LongCall(Guid portfolioId, OptionContractInput? contract = null, decimal? stop = 3m, FirstFillInput? fill = null) =>
        new(portfolioId, "AAPL", TradeDirection.Long, null, 5m, stop, [new(1, 8m, 50m), new(2, 10m, 50m)], null, null, null, fill,
            InstrumentType.Option, contract ?? Call200);

    [Fact]
    public async Task Criterion_1_a_planned_long_call_is_saved_with_its_contract()
    {
        var (app, portfolioId) = Setup();

        var id = await app.Dispatcher.Send(LongCall(portfolioId));
        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));

        trade.Should().BeEquivalentTo(new
        {
            Instrument = InstrumentType.Option,
            Status = TradeStatus.Planned,
            ContractLabel = "AAPL 15 Jan 2027 200 C",
            OptionType = (OptionType?)OptionType.Call,
            StrikePrice = (decimal?)200m,
            ExpirationDate = (DateOnly?)Expiry,
            Multiplier = 100,
            PlannedEntryPrice = (decimal?)5m,
        });
        trade.Stops.Should().ContainSingle().Which.Price.Should().Be(3m);
        trade.Targets.Select(t => (t.Price, t.Percent)).Should().Equal((8m, 50m), (10m, 50m));
    }

    [Fact]
    public async Task Criterion_2_a_first_fill_of_2_contracts_opens_the_option()
    {
        var (app, portfolioId) = Setup();

        var id = await app.Dispatcher.Send(LongCall(portfolioId, fill: new FirstFillInput(2m, 5m, 0m, app.Clock.UtcNow.AddHours(-1))));
        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));

        trade.Status.Should().Be(TradeStatus.Open);
        trade.Metrics.Should().BeEquivalentTo(new
        {
            OpenQuantity = (decimal?)2m,
            TotalEntryCost = (decimal?)1_000m,
            InitialRisk = (decimal?)400m,
            RiskPercent = (decimal?)1.6m,
            PositionSizePercent = (decimal?)4m,
            NotionalPercent = (decimal?)160m,
        });
    }

    public static TheoryData<CreateTradeCommand, string, string> BadCreates()
    {
        var portfolio = Guid.NewGuid();
        var option = LongCall(portfolio);
        var stock = new CreateTradeCommand(portfolio, "AAPL", TradeDirection.Long, null, 100m, null, [], null, null, null, null);
        return new()
        {
            { option with { Contract = Call200 with { Strike = null } }, "Contract.Strike", "Strike is required." },
            { option with { Contract = null }, "Contract", "Enter the option's contract: call or put, strike, expiration and multiplier." },
            { option with { Contract = Call200 with { Type = null } }, "Contract.Type", "Choose call or put." },
            { option with { Contract = Call200 with { Strike = 0m } }, "Contract.Strike", "Strike must be more than 0." },
            { option with { Contract = Call200 with { Multiplier = 0 } }, "Contract.Multiplier", "Multiplier must be a whole number from 1 to 10,000." },
            { option with { Contract = Call200 with { Multiplier = 10_001 } }, "Contract.Multiplier", "Multiplier must be a whole number from 1 to 10,000." },
            { option with { Contract = Call200 with { ExpirationDate = new DateOnly(1999, 12, 31) } }, "Contract.ExpirationDate", "Expiration can't be before 1 Jan 2000." },
            { option with { Contract = Call200 with { ExpirationDate = null } }, "Contract.ExpirationDate", "Expiration is required." },
            { option with { Contract = Call200 with { ExpirationDate = new DateOnly(2040, 1, 1) } }, "Contract.ExpirationDate", "Expiration can't be more than 10 years from today." },
            { stock with { Contract = new OptionContractInput(null, 200m, null) }, "Contract.Strike", "A stock trade has no option contract." },
            { stock with { Contract = new OptionContractInput(OptionType.Put, null, null) }, "Contract", "A stock trade has no option contract." },
        };
    }

    [Theory]
    [MemberData(nameof(BadCreates))]
    public async Task Criterion_9_a_bad_contract_is_refused_on_its_field_and_nothing_is_saved(CreateTradeCommand command, string field, string message)
    {
        var (app, portfolioId) = Setup();

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(command with { PortfolioId = portfolioId }))
            .Should().ThrowAsync<RequestValidationException>();

        error.Which.Errors.Should().ContainKey(field).WhoseValue.Should().Contain(message);
        app.Trades.Items.Should().BeEmpty();
        app.Trades.Saves.Should().Be(0);
    }

    [Fact]
    public async Task Criterion_4_a_first_fill_of_a_fraction_of_a_contract_is_refused()
    {
        var (app, portfolioId) = Setup();

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(LongCall(portfolioId, fill: new FirstFillInput(1.5m, 5m, 0m, app.Clock.UtcNow))))
            .Should().ThrowAsync<RequestValidationException>();

        error.Which.Errors["FirstFill.Quantity"].Should().ContainSingle().Which.Should().Be("Contracts must be a whole number.");
        app.Trades.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task A_first_fill_after_the_expiration_is_refused()
    {
        var (app, portfolioId) = Setup();
        var expired = new OptionContractInput(OptionType.Call, 200m, new DateOnly(2026, 12, 4));

        await FluentActions.Awaiting(() => app.Dispatcher.Send(LongCall(portfolioId, expired, fill: new FirstFillInput(1m, 5m, 0m, app.Clock.UtcNow))))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("This option expired on 4 Dec 2026.");
        app.Trades.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task An_old_option_can_be_logged_with_its_fills_before_the_expiration()
    {
        var (app, portfolioId) = Setup();
        var old = new OptionContractInput(OptionType.Put, 300m, new DateOnly(2020, 6, 19));

        var id = await app.Dispatcher.Send(LongCall(portfolioId, old, stop: null, fill: new FirstFillInput(1m, 5m, 0m, new DateTimeOffset(2020, 6, 1, 15, 0, 0, TimeSpan.Zero))) with
        {
            Targets = [],
        });

        (await app.Dispatcher.Send(new GetMyTradeQuery(id))).ContractLabel.Should().Be("AAPL 19 Jun 2020 300 P");
    }

    [Fact]
    public async Task Criterion_11_a_stop_at_or_above_a_long_calls_premium_is_refused()
    {
        var (app, portfolioId) = Setup();

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(LongCall(portfolioId, stop: 5m)))
            .Should().ThrowAsync<RequestValidationException>();

        error.Which.Errors["InitialStop"].Should().ContainSingle().Which.Should().Contain("below the entry");
        app.Trades.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Criterion_11_a_short_put_needs_its_stop_above_and_targets_below_the_premium()
    {
        var (app, portfolioId) = Setup();
        var put = new CreateTradeCommand(portfolioId, "SPY", TradeDirection.Short, null, 4m, 3m, [], null, null, null, null,
            InstrumentType.Option, new OptionContractInput(OptionType.Put, 500m, Expiry));

        (await FluentActions.Awaiting(() => app.Dispatcher.Send(put)).Should().ThrowAsync<RequestValidationException>())
            .Which.Errors.Should().ContainKey("InitialStop");
        (await FluentActions.Awaiting(() => app.Dispatcher.Send(put with { InitialStop = 8m, Targets = [new(1, 5m, 100m)] })).Should().ThrowAsync<RequestValidationException>())
            .Which.Errors["Targets"].Should().ContainSingle().Which.Should().Be("T1 must be below the entry (4) for a short trade.");

        var id = await app.Dispatcher.Send(put with { InitialStop = 8m, Targets = [new(1, 1m, 100m)] });
        (await app.Dispatcher.Send(new GetMyTradeQuery(id))).ContractLabel.Should().Be("SPY 15 Jan 2027 500 P");
    }

    [Fact]
    public async Task Criterion_8_the_contract_of_a_planned_option_can_change()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(LongCall(portfolioId));
        var version = (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Version;

        await app.Dispatcher.Send(new UpdateOptionContractCommand(id, Call200 with { Strike = 210m, ExpirationDate = new DateOnly(2027, 2, 19) }, version));

        var trade = await app.Dispatcher.Send(new GetMyTradeQuery(id));
        trade.ContractLabel.Should().Be("AAPL 19 Feb 2027 210 C");
        trade.Version.Should().NotBe(version);
    }

    [Fact]
    public async Task An_unchanged_contract_saves_nothing()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(LongCall(portfolioId));
        var version = (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Version;

        await app.Dispatcher.Send(new UpdateOptionContractCommand(id, Call200, version));

        app.Trades.Saves.Should().Be(1);
    }

    [Fact]
    public async Task Criterion_8_the_contract_is_locked_once_the_trade_has_fills()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(LongCall(portfolioId, fill: new FirstFillInput(1m, 5m, 0m, app.Clock.UtcNow)));
        var version = (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Version;

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new UpdateOptionContractCommand(id, Call200 with { Strike = 210m }, version)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("The contract can't change once the trade has fills.");
        app.Trades.Items.Single().StrikePrice.Should().Be(200m);
        app.Trades.Saves.Should().Be(1);
    }

    [Fact]
    public async Task A_stocks_contract_cant_be_set_and_a_bad_contract_update_is_refused_on_its_field()
    {
        var (app, portfolioId) = Setup();
        var stockId = await app.Dispatcher.Send(new CreateTradeCommand(portfolioId, "MSFT", TradeDirection.Long, null, 100m, null, [], null, null, null, null));
        var optionId = await app.Dispatcher.Send(LongCall(portfolioId));

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new UpdateOptionContractCommand(stockId, Call200, app.Trades.Items[0].Version)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("Only an option trade has a contract.");
        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(new UpdateOptionContractCommand(optionId, Call200 with { Multiplier = 0 }, app.Trades.Items[1].Version)))
            .Should().ThrowAsync<RequestValidationException>();
        error.Which.Errors.Should().ContainKey("Contract.Multiplier");
    }

    [Fact]
    public async Task Criterion_18_a_contract_change_from_a_second_tab_is_refused()
    {
        var (app, portfolioId) = Setup();
        var id = await app.Dispatcher.Send(LongCall(portfolioId));
        var stale = (await app.Dispatcher.Send(new GetMyTradeQuery(id))).Version;
        await app.Dispatcher.Send(new UpdateOptionContractCommand(id, Call200 with { Strike = 205m }, stale));

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new UpdateOptionContractCommand(id, Call200 with { Strike = 210m }, stale)))
            .Should().ThrowAsync<ConcurrencyException>().WithMessage(TradeMessages.ChangedElsewhere);
        app.Trades.Items.Single().StrikePrice.Should().Be(205m);
    }
}
