using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests;

/// <summary>Journal plan task 6: <see cref="JournalFilter"/> through <see cref="ListMyTradesQuery"/> (criteria 9, 11, 12).</summary>
public sealed class JournalFilterTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    private readonly Guid _me = Guid.NewGuid();

    private (AppHarness App, Guid PortfolioId) Setup()
    {
        var app = new AppHarness(FakeCurrentUser.User(_me));
        var portfolio = app.Portfolios.Seed(_me, "Main", 25_000m, "USD");
        return (app, portfolio.Id);
    }

    /// <summary>A long of 10 at 100 (stop 95 unless given) opened at <paramref name="openedAt"/>, closed at <paramref name="exit"/> a day later when given.</summary>
    private static async Task<Guid> TradeAsync(
        AppHarness app, Guid portfolioId, DateTimeOffset openedAt, decimal? exit = null, decimal? stop = 95m, string symbol = "AAPL", string? setup = null, int? rating = null)
    {
        var id = await app.Dispatcher.Send(new CreateTradeCommand(
            portfolioId, symbol, TradeDirection.Long, null, 100m, stop, [], setup, null, rating, new FirstFillInput(10m, 100m, 0m, openedAt)));
        if (exit is { } price)
        {
            await app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, 10m, null, price, 0m, openedAt.AddDays(1), Version(app, id)));
        }

        return id;
    }

    private static uint Version(AppHarness app, Guid id) => app.Trades.Items.Single(t => t.Id == id).Version;

    private static async Task<IReadOnlyList<Guid>> ListAsync(AppHarness app, JournalFilter filter, int pageIndex = 0, int pageSize = 25) =>
        (await app.Dispatcher.Send(new ListMyTradesQuery(filter, pageIndex, pageSize))).Items.Select(t => t.Id).ToList();

    [Fact]
    public async Task Outcome_matches_closed_trades_by_net_pnl_and_never_open_or_planned_ones()
    {
        var (app, portfolioId) = Setup();
        var win = await TradeAsync(app, portfolioId, T0, exit: 110m);
        var loss = await TradeAsync(app, portfolioId, T0.AddHours(1), exit: 90m);
        var flat = await TradeAsync(app, portfolioId, T0.AddHours(2), exit: 100m);
        await TradeAsync(app, portfolioId, T0.AddHours(3));
        await app.Dispatcher.Send(new CreateTradeCommand(portfolioId, "MSFT", TradeDirection.Long, null, 100m, 95m, [], null, null, null, null));

        (await ListAsync(app, new JournalFilter(Outcome: TradeOutcome.Win))).Should().Equal(win);
        (await ListAsync(app, new JournalFilter(Outcome: TradeOutcome.Loss))).Should().Equal(loss);
        (await ListAsync(app, new JournalFilter(Outcome: TradeOutcome.Breakeven))).Should().Equal(flat);
    }

    [Fact]
    public async Task Has_stop_splits_trades_by_their_initial_stop()
    {
        var (app, portfolioId) = Setup();
        var stopped = await TradeAsync(app, portfolioId, T0, exit: 110m);
        var unstopped = await TradeAsync(app, portfolioId, T0.AddHours(1), exit: 110m, stop: null);

        (await ListAsync(app, new JournalFilter(HasStop: true))).Should().Equal(stopped);
        (await ListAsync(app, new JournalFilter(HasStop: false))).Should().Equal(unstopped);
    }

    [Fact]
    public async Task R_and_pnl_percent_sorts_put_trades_without_one_last_and_page_after_the_calculation()
    {
        var (app, portfolioId) = Setup();
        var twoR = await TradeAsync(app, portfolioId, T0, exit: 110m);            // +2 R, +10 %
        var minusOneR = await TradeAsync(app, portfolioId, T0.AddHours(1), exit: 95m); // -1 R, -5 %
        var noStop = await TradeAsync(app, portfolioId, T0.AddHours(2), exit: 120m, stop: null); // no R, +20 %
        var fourR = await TradeAsync(app, portfolioId, T0.AddHours(3), exit: 120m); // +4 R, +20 %

        (await ListAsync(app, new JournalFilter(Sort: JournalSort.RDesc))).Should().Equal(fourR, twoR, minusOneR, noStop);
        (await ListAsync(app, new JournalFilter(Sort: JournalSort.RAsc))).Should().Equal(minusOneR, twoR, fourR, noStop);

        // Equal P&L % keeps the newest opened first.
        (await ListAsync(app, new JournalFilter(Sort: JournalSort.PnlPercentDesc))).Should().Equal(fourR, noStop, twoR, minusOneR);
        (await ListAsync(app, new JournalFilter(Sort: JournalSort.PnlPercentAsc))).Should().Equal(minusOneR, twoR, fourR, noStop);

        var page = await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter(HasStop: true, Sort: JournalSort.RDesc), 1, 2));
        page.TotalCount.Should().Be(3);
        page.Items.Select(t => t.Id).Should().Equal(minusOneR);
    }

    [Fact]
    public async Task The_close_date_basis_matches_close_times_and_never_open_or_planned_trades()
    {
        var (app, portfolioId) = Setup();
        var closedInRange = await TradeAsync(app, portfolioId, T0.AddDays(-3), exit: 110m);  // closes T0 - 2 days
        await TradeAsync(app, portfolioId, T0.AddDays(-10), exit: 110m);                      // closes T0 - 9 days
        await TradeAsync(app, portfolioId, T0.AddDays(-2));                                    // open, opened in range
        var closedSorted = await TradeAsync(app, portfolioId, T0.AddDays(-4), exit: 110m);     // closes T0 - 3 days

        var byClose = new JournalFilter(DateBasis: JournalDateBasis.Closed, FromUtc: T0.AddDays(-5), ToUtc: T0);
        (await ListAsync(app, byClose with { Sort = JournalSort.ClosedDesc })).Should().Equal(closedInRange, closedSorted);
        (await ListAsync(app, byClose with { Sort = JournalSort.ClosedAsc })).Should().Equal(closedSorted, closedInRange);

        // The same range on the open date also includes the open trade.
        (await ListAsync(app, byClose with { DateBasis = JournalDateBasis.Opened })).Should().HaveCount(3);
    }

    [Fact]
    public async Task Setups_match_ignoring_case_and_spaces_and_several_labels_must_all_be_on_the_trade()
    {
        var (app, portfolioId) = Setup();
        var orb = await TradeAsync(app, portfolioId, T0, setup: "ORB");
        var orbLower = await TradeAsync(app, portfolioId, T0.AddHours(1), setup: "orb ");
        await TradeAsync(app, portfolioId, T0.AddHours(2), setup: "Breakout");

        var breakout = Label(app, _me, LabelKind.Tag, "Breakout");
        var earnings = Label(app, _me, LabelKind.Tag, "Earnings");
        var moved = Label(app, _me, LabelKind.Mistake, "Moved stop");
        Tag(app, orb, breakout, earnings, moved);
        Tag(app, orbLower, breakout);

        (await ListAsync(app, new JournalFilter(Setup: " Orb"))).Should().Equal(orbLower, orb);
        (await ListAsync(app, new JournalFilter(TagIds: [breakout.Id]))).Should().Equal(orbLower, orb);
        (await ListAsync(app, new JournalFilter(TagIds: [breakout.Id, earnings.Id]))).Should().Equal(orb);
        (await ListAsync(app, new JournalFilter(TagIds: [breakout.Id], MistakeIds: [moved.Id]))).Should().Equal(orb);

        // A mistake's id given as a tag matches nothing.
        (await ListAsync(app, new JournalFilter(TagIds: [moved.Id]))).Should().BeEmpty();
    }

    [Fact]
    public async Task Another_users_label_id_in_the_filter_matches_nothing()
    {
        var (app, portfolioId) = Setup();
        var other = Guid.NewGuid();
        var mine = await TradeAsync(app, portfolioId, T0);
        var theirs = Label(app, other, LabelKind.Tag, "Breakout");

        (await ListAsync(app, new JournalFilter(TagIds: [theirs.Id]))).Should().BeEmpty();
        (await ListAsync(app, new JournalFilter())).Should().Equal(mine);
    }

    [Fact]
    public async Task Direction_style_rating_and_portfolio_filter_together()
    {
        var (app, portfolioId) = Setup();
        var second = app.Portfolios.Seed(_me, "Second", 10_000m, "USD").Id;
        var match = await TradeAsync(app, portfolioId, T0, rating: 4);
        await TradeAsync(app, portfolioId, T0.AddHours(1), rating: 3);
        await TradeAsync(app, second, T0.AddHours(2), rating: 4);

        (await ListAsync(app, new JournalFilter(PortfolioId: portfolioId, Direction: TradeDirection.Long, Style: TradeStyle.Day, Rating: 4))).Should().Equal(match);
        (await ListAsync(app, new JournalFilter(Direction: TradeDirection.Short))).Should().BeEmpty();
    }

    public static TheoryData<JournalFilter, string> BadFilters()
    {
        var data = new TheoryData<JournalFilter, string>();
        data.Add(new JournalFilter(FromUtc: T0, ToUtc: T0.AddDays(-1)), JournalFilterValidator.DateOrderMessage);
        data.Add(new JournalFilter(TagIds: Enumerable.Range(0, 21).Select(_ => Guid.NewGuid()).ToList()), JournalFilterValidator.TooManyTagsMessage);
        data.Add(new JournalFilter(MistakeIds: Enumerable.Range(0, 21).Select(_ => Guid.NewGuid()).ToList()), JournalFilterValidator.TooManyMistakesMessage);
        data.Add(new JournalFilter(Rating: 6), Rating.Check(6)!);
        return data;
    }

    [Theory]
    [MemberData(nameof(BadFilters))]
    public async Task Bad_filters_are_refused_with_a_message(JournalFilter filter, string message)
    {
        var (app, _) = Setup();

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(new ListMyTradesQuery(filter)))
            .Should().ThrowAsync<RequestValidationException>();

        error.Which.Errors.Values.SelectMany(v => v).Should().Contain(message);
    }

    [Fact]
    public async Task Twenty_tag_and_twenty_mistake_ids_are_accepted()
    {
        var (app, _) = Setup();
        var twenty = Enumerable.Range(0, 20).Select(_ => Guid.NewGuid()).ToList();

        (await ListAsync(app, new JournalFilter(TagIds: twenty, MistakeIds: twenty))).Should().BeEmpty();
    }

    private static TradeLabel Label(AppHarness app, Guid owner, LabelKind kind, string name)
    {
        var label = new TradeLabel(owner, kind, LabelName.Create(name), T0);
        app.Trades.Labels.Add(label);
        return label;
    }

    private static void Tag(AppHarness app, Guid tradeId, params TradeLabel[] labels) =>
        app.Trades.Items.Single(t => t.Id == tradeId).SetLabels(labels, T0);
}
