using TradeJournal.Domain.Dashboard;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Tests;

/// <summary>Dashboard plan task 3: the dashboard's figures (criteria 3 to 7, 10 to 15 and 19 to 21).</summary>
public sealed class DashboardCalculatorTests
{
    /// <summary>Tuesday 2026-12-15 10:00 in New York.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);

    private static readonly DashboardPortfolio Main = new(Guid.NewGuid(), "Main", "USD", 10_000m);
    private static readonly DashboardPortfolio Euro = new(Guid.NewGuid(), "Euro", "EUR", 20_000m);

    private readonly List<JournalStatsTrade> _trades = [];

    [Fact]
    public void Criterion_3_the_period_figures_are_the_stats_calculators()
    {
        var pnl = new[] { 200m, 100m, 0m, -50m, -150m };
        for (var i = 0; i < pnl.Length; i++)
        {
            Closed(Main, Now.AddDays(i - 6), pnl[i]);
        }

        Closed(Main, Now.AddMonths(-1), 999m);

        var dashboard = Calculate(DashboardPeriod.Month);

        dashboard.Period.Should().BeEquivalentTo(new { Trades = 5, WinRate = 40m, TotalR = 1m, ProfitFactor = 1.5m, ExpectancyR = 0.2m });
        dashboard.Period.Currencies.Should().ContainSingle().Which.NetPnl.Should().Be(100m);
        dashboard.Period.Should().BeEquivalentTo(JournalStatsCalculator.Calculate(_trades.Take(5).ToList(), [], TimeZoneInfo.Utc));
    }

    [Fact]
    public void Criterion_4_the_last_day_of_last_month_counts_in_the_quarter_but_not_the_month()
    {
        // 23:30 on 30 November in New York is already December in UTC.
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        Closed(Main, new DateTimeOffset(2026, 12, 1, 4, 30, 0, TimeSpan.Zero), 100m);

        Calculate(DashboardPeriod.Month, zone: zone).Period.Trades.Should().Be(0);
        Calculate(DashboardPeriod.Quarter, zone: zone).Period.Trades.Should().Be(1);
    }

    [Fact]
    public void Criteria_5_and_6_a_portfolios_balance_returns_exposure_and_open_risk()
    {
        Closed(Main, Now.AddDays(-2), 300m);
        Closed(Main, Now.AddDays(-1), -100m);
        Closed(Main, Now.AddMonths(-1), 200m);

        // 150 bought at 50 and 50 sold at 51: 50 realised and 100 still held.
        var open = Open(Main, Now.AddDays(-3), stop: 48m, quantity: 150m, price: 50m);
        open.AddFill(FillSide.Sell, Quantity.Create(50m), Price.Create(51m), 0m, Now.AddDays(-2), Now);
        Recalculate(open);

        var summary = Calculate(DashboardPeriod.Month).Portfolios.Should().ContainSingle().Subject;

        summary.Should().BeEquivalentTo(new
        {
            Balance = 10_450m,
            AllTimeNetPnl = 450m,
            AllTimeReturnPercent = 4.5m,
            PeriodNetPnl = 200m,
            PeriodReturnPercent = 2m,
            PeriodTrades = 2,
            PeriodWinRate = 50m,
            OpenTrades = 1,
            OpenTradesWithoutStop = 0,
            ExposurePercent = 50m,
            OpenRisk = 200m,
            OpenRiskPercent = 2m,
            HasTrades = true,
        });
    }

    [Fact]
    public void Criteria_7_and_10_open_risk_adds_up_and_leaves_out_risk_free_trades_and_trades_without_a_stop()
    {
        Open(Main, Now.AddDays(-4), stop: 98m);
        Open(Main, Now.AddDays(-3), stop: 95m);
        var free = Open(Main, Now.AddDays(-2), stop: 95m);
        free.MoveStop(Price.Create(101m), Now);
        Recalculate(free);
        Open(Main, Now.AddDays(-1), stop: null);

        var dashboard = Calculate(DashboardPeriod.Month);

        dashboard.Portfolios.Single().Should().BeEquivalentTo(new { OpenTrades = 4, OpenTradesWithoutStop = 1, OpenRisk = 70m, OpenRiskPercent = 0.7m, ExposurePercent = 40m });
        dashboard.Totals.Should().BeEquivalentTo(new { OpenTrades = 4, OpenTradesWithoutStop = 1 });
        dashboard.Attention.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Kind = AttentionKind.NoStop, TotalCount = 1 });
    }

    [Fact]
    public void Criterion_11_expiring_options_count_from_today_and_not_from_the_open_date()
    {
        // Opened months ago, so the days from the open date are all far more than 7.
        var today = new DateOnly(2026, 12, 15);
        var opened = Now.AddMonths(-3);
        var past = Option(Main, opened, today.AddDays(-1));
        var zero = Option(Main, opened.AddHours(1), today);
        var seven = Option(Main, opened.AddHours(2), today.AddDays(7));
        Option(Main, opened.AddHours(3), today.AddDays(8));

        var dashboard = Calculate(DashboardPeriod.Month);

        dashboard.Attention.Select(g => g.Kind).Should().Equal(AttentionKind.PastExpiration, AttentionKind.ExpiringSoon);
        dashboard.Attention[0].Items.Select(i => (i.Source.Trade.Id, i.DaysLeft)).Should().Equal((past.Id, -1));
        dashboard.Attention[1].Items.Select(i => (i.Source.Trade.Id, i.DaysLeft)).Should().Equal((zero.Id, 0), (seven.Id, 7));
        dashboard.OpenPositions.Select(o => (o.DaysLeft, o.PastExpiration)).Should().Equal((-1, true), (0, false), (7, false), (8, false));
    }

    [Fact]
    public void The_days_to_an_expiration_use_the_new_york_date()
    {
        // 03:00 UTC on the 16th is still the 15th in New York.
        Option(Main, Now.AddDays(-1), new DateOnly(2026, 12, 15));

        var dashboard = Calculate(DashboardPeriod.Month, now: new DateTimeOffset(2026, 12, 16, 3, 0, 0, TimeSpan.Zero));

        dashboard.OpenPositions.Single().Should().BeEquivalentTo(new { DaysLeft = 0, PastExpiration = false });
    }

    [Fact]
    public void Criterion_12_only_trades_closed_in_the_period_with_no_rating_and_no_notes_are_not_reviewed()
    {
        var first = Closed(Main, Now.AddDays(-5), 10m, reviewed: false);
        var second = Closed(Main, Now.AddDays(-4), 10m, reviewed: false);
        Closed(Main, Now.AddDays(-3), 10m, reviewed: false).EditDetails(null, Price.Create(100m), null, null, Rating.Create(3), Now);
        Closed(Main, Now.AddDays(-2), 10m, reviewed: false).EditDetails(null, Price.Create(100m), null, "Followed the plan", null, Now);
        Closed(Main, Now.AddMonths(-1), 10m, reviewed: false);

        var group = Calculate(DashboardPeriod.Month).Attention.Should().ContainSingle().Subject;

        group.Kind.Should().Be(AttentionKind.NotReviewed);
        group.Items.Select(i => i.Source.Trade.Id).Should().Equal(second.Id, first.Id);
    }

    [Fact]
    public void Criterion_13_each_kind_lists_ten_and_counts_them_all()
    {
        var trades = Enumerable.Range(0, 12).Select(i => Open(Main, Now.AddDays(-i - 1), stop: null)).ToList();

        var group = Calculate(DashboardPeriod.Month).Attention.Should().ContainSingle().Subject;

        group.TotalCount.Should().Be(12);
        group.Items.Select(i => i.Source.Trade.Id).Should().Equal(trades.AsEnumerable().Reverse().Take(10).Select(t => t.Id), "the oldest opened come first");
    }

    [Fact]
    public void Criterion_14_the_fifty_oldest_open_trades_show_and_all_are_counted()
    {
        var trades = Enumerable.Range(0, 60).Select(i => Open(Main, Now.AddHours(-i - 1), stop: 95m)).ToList();

        var dashboard = Calculate(DashboardPeriod.Today);

        dashboard.OpenPositionsTotal.Should().Be(60);
        dashboard.OpenPositions.Select(o => o.Source.Trade.Id).Should().Equal(trades.AsEnumerable().Reverse().Take(50).Select(t => t.Id));
    }

    [Fact]
    public void Criterion_15_the_totals_keep_currencies_apart_and_combine_the_rest()
    {
        Closed(Main, Now.AddDays(-2), 100m);
        Closed(Euro, Now.AddDays(-1), -50m);

        var dashboard = Calculate(DashboardPeriod.Month, portfolios: [Main, Euro]);

        dashboard.Portfolios.Select(p => (p.Portfolio.Name, p.PeriodNetPnl)).Should().Equal(("Euro", -50m), ("Main", 100m));
        dashboard.Totals.Should().BeEquivalentTo(new { PeriodTrades = 2, PeriodWinRate = 50m, PeriodTotalR = 0.5m });
        dashboard.Totals.PeriodNetPnl.Should().Equal(new CurrencyAmount("EUR", -50m), new CurrencyAmount("USD", 100m));

        // A currency with nothing closed still has its 0.
        Calculate(DashboardPeriod.Today, portfolios: [Main, Euro]).Totals.PeriodNetPnl
            .Should().Equal(new CurrencyAmount("EUR", 0m), new CurrencyAmount("USD", 0m));
    }

    [Theory]
    [InlineData(new[] { -1, 1, 1, 1 }, TradeOutcome.Win, 3)]
    [InlineData(new[] { 1, -1, -1 }, TradeOutcome.Loss, 2)]
    [InlineData(new[] { 1, 0, 1 }, TradeOutcome.Win, 1)]
    [InlineData(new[] { 1, 1, 0 }, null, 0)]
    [InlineData(new int[0], null, 0)]
    public void Criterion_19_the_streak_is_the_run_at_the_end_whatever_the_period(int[] results, TradeOutcome? outcome, int length)
    {
        for (var i = 0; i < results.Length; i++)
        {
            Closed(Main, Now.AddMonths(-2).AddDays(i), results[i] * 100m);
        }

        // Added last but closed first, so only the close time can put it in its place.
        Closed(Main, Now.AddMonths(-3), 0m);

        Calculate(DashboardPeriod.Today).CurrentStreak.Should().Be(new CurrentStreak(outcome, length));
    }

    [Fact]
    public void Criterion_20_the_three_setups_with_the_highest_total_r()
    {
        Closed(Main, Now.AddDays(-1), 300m, setup: "ORB");
        Closed(Main, Now.AddDays(-1), 200m, setup: "Pullback");
        Closed(Main, Now.AddDays(-1), -100m, setup: "Breakout");
        Closed(Main, Now.AddDays(-1), 50m, setup: "Gap");
        Closed(Main, Now.AddDays(-1), 900m);
        Closed(Main, Now.AddDays(-1), 900m, setup: "No stop used", stop: null);

        Calculate(DashboardPeriod.Month).TopSetups.Select(s => (s.Label, s.TotalR)).Should().Equal(("ORB", 3m), ("Pullback", 2m), ("Gap", 0.5m));
    }

    [Fact]
    public void Setups_with_the_same_total_r_go_by_trades_then_by_name()
    {
        Closed(Main, Now.AddDays(-1), 100m, setup: "Beta");
        Closed(Main, Now.AddDays(-1), 100m, setup: "alpha");
        Closed(Main, Now.AddDays(-1), 50m, setup: "Zeta");
        Closed(Main, Now.AddDays(-1), 50m, setup: "Zeta");

        Calculate(DashboardPeriod.Month).TopSetups.Select(s => s.Label).Should().Equal("Zeta", "alpha", "Beta");
    }

    [Fact]
    public void Criterion_21_the_five_latest_closed_trades_whatever_the_period()
    {
        var trades = Enumerable.Range(1, 7).Select(i => Closed(Main, Now.AddMonths(-i), 10m)).ToList();

        Calculate(DashboardPeriod.Today).RecentlyClosed.Select(t => t.Trade.Id).Should().Equal(trades.Take(5).Select(t => t.Id));
    }

    [Fact]
    public void Deleted_trades_and_trades_of_other_portfolios_are_left_out()
    {
        Closed(Main, Now.AddDays(-1), 100m).Delete(TradeBuilder.Owner, Now);
        Open(Main, Now.AddDays(-1), stop: null).Delete(TradeBuilder.Owner, Now);
        Closed(Euro, Now.AddDays(-1), 100m);

        var dashboard = Calculate(DashboardPeriod.AllTime);

        dashboard.Period.Trades.Should().Be(0);
        dashboard.Portfolios.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Balance = 10_000m, HasTrades = false });
        dashboard.OpenPositions.Should().BeEmpty();
        dashboard.Attention.Should().BeEmpty();
        dashboard.RecentlyClosed.Should().BeEmpty();
        dashboard.CurrentStreak.Should().Be(CurrentStreak.None);
    }

    private Dashboard.Dashboard Calculate(
        DashboardPeriod period, DateTimeOffset? now = null, TimeZoneInfo? zone = null, IReadOnlyList<DashboardPortfolio>? portfolios = null)
    {
        var at = now ?? Now;
        var (from, to) = DashboardPeriods.Range(period, at, zone ?? TimeZoneInfo.Utc);
        return DashboardCalculator.Calculate(_trades, portfolios ?? [Main], [], from, to, at, zone ?? TimeZoneInfo.Utc);
    }

    /// <summary>A long of 10 at 100 with a stop at 90 (1 R = 100), closed an hour after it opened for the given net P&amp;L.</summary>
    private Trade Closed(DashboardPortfolio portfolio, DateTimeOffset closedAt, decimal pnl, string? setup = null, decimal? stop = 90m, bool reviewed = true)
    {
        var opened = closedAt.AddHours(-1);
        var trade = Planned(portfolio, opened, setup, reviewed ? 3 : null);
        trade.AddFill(FillSide.Buy, Quantity.Create(10m), Price.Create(100m), 0m, opened, closedAt);
        trade.SetInitialStop(Price.CreateOptional(stop), closedAt);
        trade.AddFill(FillSide.Sell, Quantity.Create(10m), Price.Create(100m + (pnl / 10m)), 0m, closedAt, closedAt);
        return Add(trade, portfolio);
    }

    private Trade Open(DashboardPortfolio portfolio, DateTimeOffset opened, decimal? stop, decimal quantity = 10m, decimal price = 100m)
    {
        var trade = Planned(portfolio, opened, null, null);
        trade.AddFill(FillSide.Buy, Quantity.Create(quantity), Price.Create(price), 0m, opened, Now);
        trade.SetInitialStop(Price.CreateOptional(stop), Now);
        return Add(trade, portfolio);
    }

    private Trade Option(DashboardPortfolio portfolio, DateTimeOffset opened, DateOnly expiration)
    {
        var trade = new Trade(
            TradeBuilder.Owner, portfolio.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, null, null, null, null, opened,
            InstrumentType.Option, TradeBuilder.Contract(OptionType.Call, 200m, expiration));
        trade.AddFill(FillSide.Buy, Quantity.Create(1m), Price.Create(3m), 0m, opened, Now);
        trade.SetInitialStop(Price.Create(1m), Now);
        return Add(trade, portfolio);
    }

    private static Trade Planned(DashboardPortfolio portfolio, DateTimeOffset at, string? setup, int? rating) =>
        new(TradeBuilder.Owner, portfolio.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, null, setup, null, rating is { } r ? Rating.Create(r) : null, at);

    private Trade Add(Trade trade, DashboardPortfolio portfolio)
    {
        _trades.Add(Input(trade, portfolio));
        return trade;
    }

    private void Recalculate(Trade trade)
    {
        var index = _trades.FindIndex(t => t.Trade == trade);
        _trades[index] = Input(trade, Main);
    }

    private static JournalStatsTrade Input(Trade trade, DashboardPortfolio portfolio) =>
        new(trade, TradeCalculator.Calculate(trade, portfolio.StartingBalance, Now), portfolio.Id, portfolio.Name, portfolio.CurrencyCode, portfolio.StartingBalance);
}
