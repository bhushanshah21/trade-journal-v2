using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>Journal plan task 3: outcomes and every figure of <see cref="JournalStatsCalculator"/> (criteria 13 to 19).</summary>
public sealed class JournalStatsCalculatorTests
{
    private static readonly Guid UsdPortfolio = Guid.NewGuid();
    private static readonly Guid EurPortfolio = Guid.NewGuid();
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    [Theory]
    [InlineData(102, TradeOutcome.Win)]
    [InlineData(100, TradeOutcome.Breakeven)]
    [InlineData(99, TradeOutcome.Loss)]
    public void The_outcome_goes_by_the_sign_of_net_pnl(decimal exit, TradeOutcome outcome)
    {
        var item = Closed(exit, 0);

        TradeOutcomes.Of(item.Metrics).Should().Be(outcome);
        TradeOutcomes.ForClosed(item.Trade, item.Metrics).Should().Be(outcome);
    }

    [Fact]
    public void Fees_count_towards_the_outcome()
    {
        var trade = Long();
        trade.Buy(100, 100m, 0, fees: 1m);
        trade.Sell(100, 100.01m, 10, fees: 1m);

        TradeOutcomes.Of(TradeCalculator.Calculate(trade, 25_000m, Now)).Should().Be(TradeOutcome.Loss, "+1 gross minus 2 fees is a loss");
    }

    [Fact]
    public void Open_and_planned_trades_have_no_outcome()
    {
        var open = Long();
        open.Buy(10, 100m);

        TradeOutcomes.ForClosed(open, TradeCalculator.Calculate(open, null, Now)).Should().BeNull();
        TradeOutcomes.ForClosed(Long(), TradeCalculator.Calculate(Long(), null, Now)).Should().BeNull();
    }

    [Fact]
    public void Criterion_13_outcome_counts_win_rate_net_pnl_and_profit_factor()
    {
        var stats = Calculate(Criterion13Trades());

        stats.Trades.Should().Be(5);
        stats.Wins.Should().Be(2);
        stats.Losses.Should().Be(2);
        stats.Breakevens.Should().Be(1);
        stats.WinRate.Should().Be(40m);
        var usd = stats.Currencies.Should().ContainSingle().Subject;
        usd.CurrencyCode.Should().Be("USD");
        usd.NetPnl.Should().Be(100m);
        usd.ProfitFactor.Should().Be(1.5m);
        stats.ProfitFactor.Should().Be(1.5m, "one currency shows one profit factor");
        usd.AverageWin.Should().Be(150m);
        usd.AverageLoss.Should().Be(-100m);
        usd.LargestWin.Should().Be(200m);
        usd.LargestLoss.Should().Be(-150m);
        usd.Fees.Should().Be(0m);
        usd.Curve.Select(p => p.Value).Should().Equal(200m, 300m, 300m, 250m, 100m);
    }

    [Fact]
    public void Criterion_14_r_figures_streaks_and_drawdown()
    {
        var stats = Calculate(Criterion13Trades());

        stats.TradesWithR.Should().Be(5);
        stats.AverageR.Should().Be(0.2m);
        stats.MedianR.Should().Be(0m);
        stats.TotalR.Should().Be(1m);
        stats.ExpectancyR.Should().Be(0.2m);
        stats.LongestWinStreak.Should().Be(2);
        stats.LongestLossStreak.Should().Be(2);
        stats.MaxDrawdownR.Should().Be(2m);
        stats.LargestWinR.Should().Be(2m);
        stats.LargestLossR.Should().Be(-1.5m);
        stats.RCurve.Select(p => p.Value).Should().Equal(2m, 3m, 3m, 2.5m, 1m);
        stats.RCurve.Select(p => p.ClosedAtUtc).Should().BeInAscendingOrder();
    }

    [Fact]
    public void Percent_figures_and_holding_times()
    {
        var stats = Calculate(Criterion13Trades());

        stats.AverageWinPercent.Should().Be(1.5m);
        stats.AverageLossPercent.Should().Be(-1m);
        stats.LargestWinPercent.Should().Be(2m);
        stats.LargestLossPercent.Should().Be(-1.5m);
        stats.AveragePnlPercent.Should().Be(0.2m);
        stats.AverageHoldingWinners.Should().Be(TimeSpan.FromMinutes(60));
        stats.AverageHoldingLosers.Should().Be(TimeSpan.FromMinutes(60));
        stats.AccountPercent.Should().Be(0.4m, "100 on a 25,000 balance, one portfolio");
    }

    [Fact]
    public void The_median_of_an_even_count_is_the_mean_of_the_middle_two()
    {
        var stats = Calculate([Closed(101, 0), Closed(102, 1), Closed(103, 2), Closed(99, 3)]);

        stats.MedianR.Should().Be(1.5m, "R of -1, 1, 2, 3");
    }

    [Fact]
    public void Criterion_15_r_buckets_include_their_lower_edge()
    {
        decimal[] exits = [97.5m, 98m, 99m, 99.7m, 100m, 101m, 102.9m, 103m];
        var stats = Calculate(exits.Select((e, i) => Closed(e, i)).ToList());

        stats.RDistribution.Select(b => b.Count).Should().Equal(1, 1, 2, 1, 1, 1, 1);
        stats.RDistribution.Select(b => b.Label).Should().Equal(
            "Below \u22122", "\u22122 to \u22121", "\u22121 to 0", "0 to 1", "1 to 2", "2 to 3", "3 or more");
        stats.RDistribution[0].From.Should().BeNull();
        stats.RDistribution[^1].To.Should().BeNull();
        JournalStatsCalculator.BucketIndex(-2m).Should().Be(1);
        JournalStatsCalculator.BucketIndex(-1m).Should().Be(2);
        JournalStatsCalculator.BucketIndex(3m).Should().Be(6);
        JournalStatsCalculator.BucketIndex(-2.0001m).Should().Be(0);
    }

    [Fact]
    public void Criterion_16_a_trade_without_a_stop_counts_in_everything_but_r()
    {
        var stats = Calculate([Closed(102, 0), Closed(95, 1, stop: false)]);

        stats.Trades.Should().Be(2);
        stats.Losses.Should().Be(1);
        stats.WinRate.Should().Be(50m);
        stats.Currencies.Single().NetPnl.Should().Be(-300m);
        stats.TradesWithoutStop.Should().Be(1);
        stats.TradesWithR.Should().Be(1);
        stats.TotalR.Should().Be(2m);
        stats.LargestLossR.Should().BeNull("the only loss had no stop");
        stats.RDistribution.Sum(b => b.Count).Should().Be(1);
        stats.RCurve.Should().ContainSingle();
        stats.MaxDrawdownR.Should().Be(0m);
    }

    [Fact]
    public void Criterion_17_open_planned_and_deleted_trades_never_count()
    {
        var open = Long();
        open.Buy(100, 100m);
        var planned = Long();
        var deleted = Closed(150, 5);
        deleted.Trade.Delete(Owner, Now);

        var stats = Calculate([Closed(102, 0), Item(open), Item(planned), deleted]);

        stats.Trades.Should().Be(1);
        stats.OpenTradesLeftOut.Should().Be(1);
        stats.PlannedTradesLeftOut.Should().Be(1);
        stats.Currencies.Single().NetPnl.Should().Be(200m);
    }

    [Fact]
    public void Nothing_divides_by_zero_with_no_trades_no_losses_or_no_stops()
    {
        var empty = Calculate([]);
        empty.Trades.Should().Be(0);
        empty.WinRate.Should().BeNull();
        empty.Currencies.Should().BeEmpty();
        empty.ProfitFactor.Should().BeNull();
        empty.AverageR.Should().BeNull();
        empty.MedianR.Should().BeNull();
        empty.MaxDrawdownR.Should().BeNull();
        empty.AccountPercent.Should().BeNull();
        empty.RDistribution.Should().HaveCount(7).And.OnlyContain(b => b.Count == 0);

        var noLosses = Calculate([Closed(102, 0, stop: false), Closed(101, 1, stop: false)]);
        noLosses.Currencies.Single().ProfitFactor.Should().BeNull("there are no losses");
        noLosses.ProfitFactor.Should().BeNull();
        noLosses.Currencies.Single().AverageLoss.Should().BeNull();
        noLosses.AverageR.Should().BeNull();
        noLosses.TotalR.Should().BeNull();
        noLosses.AverageHoldingLosers.Should().BeNull();
    }

    [Fact]
    public void Criterion_18_money_is_per_currency_account_percent_per_portfolio_and_rates_combine()
    {
        var stats = Calculate(
        [
            Closed(102, 0),
            Closed(99, 1),
            Closed(101, 2, portfolio: EurPortfolio, currency: "EUR", balance: 10_000m, portfolioName: "Euro"),
            Closed(98, 3, portfolio: EurPortfolio, currency: "EUR", balance: 10_000m, portfolioName: "Euro"),
            Closed(99.5m, 4, portfolio: EurPortfolio, currency: "EUR", balance: 10_000m, portfolioName: "Euro"),
        ]);

        stats.Currencies.Select(c => c.CurrencyCode).Should().Equal("EUR", "USD");
        var eur = stats.Currencies[0];
        var usd = stats.Currencies[1];
        usd.NetPnl.Should().Be(100m);
        usd.ProfitFactor.Should().Be(2m);
        eur.NetPnl.Should().Be(-150m);
        eur.ProfitFactor.Should().Be(0.4m);
        stats.ProfitFactor.Should().BeNull("two currencies are never combined");
        stats.AccountPercent.Should().BeNull("two portfolios have no single account %");
        stats.WinRate.Should().Be(40m);
        stats.TotalR.Should().Be(-0.5m, "R of 2, -1, 1, -2 and -0.5");

        var portfolios = stats.Breakdowns[JournalBreakdownKind.Portfolio];
        portfolios.Select(p => p.Label).Should().Equal("Euro", "Main");
        portfolios[0].AccountPercent.Should().Be(-1.5m, "-150 on 10,000");
        portfolios[0].NetPnl.Should().Equal(new CurrencyAmount("EUR", -150m));
        portfolios[1].AccountPercent.Should().Be(0.4m, "100 on 25,000");
    }

    [Fact]
    public void Criterion_19_a_trade_counts_once_under_each_of_its_tags()
    {
        var breakout = new TradeLabel(Owner, LabelKind.Tag, Domain.Journal.LabelName.Create("Breakout"), T0);
        var earnings = new TradeLabel(Owner, LabelKind.Tag, Domain.Journal.LabelName.Create("Earnings"), T0);
        var moved = new TradeLabel(Owner, LabelKind.Mistake, Domain.Journal.LabelName.Create("Moved stop"), T0);
        var both = Closed(102, 0);
        both.Trade.SetLabels([breakout, earnings], Now);
        var one = Closed(99, 1);
        one.Trade.SetLabels([breakout, moved], Now);
        var none = Closed(101, 2);

        var stats = JournalStatsCalculator.Calculate([both, one, none], [breakout, earnings, moved], TimeZoneInfo.Utc);

        var tags = stats.Breakdowns[JournalBreakdownKind.Tag];
        tags.Select(t => (t.Label, t.Trades)).Should().Equal(("Breakout", 2), ("Earnings", 1));
        tags[0].WinRate.Should().Be(50m);
        tags[0].TotalR.Should().Be(1m);
        tags[0].AverageR.Should().Be(0.5m);
        tags[0].NetPnl.Should().Equal(new CurrencyAmount("USD", 100m));
        tags[0].Key.Should().Be(breakout.Id.ToString());
        tags.Sum(t => t.Trades).Should().Be(3, "tag rows don't add up to the 3 trades");
        stats.Breakdowns[JournalBreakdownKind.Mistake].Should().ContainSingle().Which.Label.Should().Be("Moved stop");
    }

    [Fact]
    public void Setups_group_ignoring_case_and_spaces()
    {
        var stats = Calculate([Closed(102, 0, setup: "ORB"), Closed(99, 1, setup: "orb "), Closed(101, 2, setup: "Pullback"), Closed(101, 3)]);

        var setups = stats.Breakdowns[JournalBreakdownKind.Setup];
        setups.Select(s => (s.Label, s.Trades)).Should().Equal(("ORB", 2), ("Pullback", 1), (JournalStatsCalculator.NoSetupLabel, 1));
        setups[0].Key.Should().Be("ORB");
    }

    [Fact]
    public void Breakdowns_by_instrument_direction_style_and_rating()
    {
        var call = LongCall(plannedEntry: 5m);
        call.AddFill(FillSide.Buy, Quantity.Create(1), Price.Create(5m), 0m, T0, Now);
        call.AddFill(FillSide.Sell, Quantity.Create(1), Price.Create(6m), 0m, T0.AddMinutes(30), Now);
        var shortTrade = Short(plannedEntry: 50m);
        shortTrade.Sell(10, 50m, 0);
        shortTrade.Buy(10, 49m, 1440 * 2);

        var stats = Calculate([Closed(102, 0, rating: 4), Closed(99, 1, rating: 2), Item(call), Item(shortTrade)]);

        stats.Breakdowns[JournalBreakdownKind.Instrument].Select(r => (r.Label, r.Trades)).Should().Equal(("Stock", 3), ("Option", 1));
        stats.Breakdowns[JournalBreakdownKind.Direction].Select(r => (r.Label, r.Trades)).Should().Equal(("Long", 3), ("Short", 1));
        stats.Breakdowns[JournalBreakdownKind.Style].Select(r => (r.Label, r.Trades)).Should().Equal(("Day", 3), ("Swing", 1));
        stats.Breakdowns[JournalBreakdownKind.Rating].Select(r => (r.Label, r.Trades)).Should().Equal(("2", 1), ("4", 1), (JournalStatsCalculator.NoRatingLabel, 2));
    }

    [Fact]
    public void Month_and_weekday_use_the_users_time_zone_across_a_daylight_saving_change()
    {
        // US daylight saving time ended at 2:00 on Sunday 1 November 2026 (06:00 UTC).
        var items = new[]
        {
            ClosedAt(new DateTimeOffset(2026, 11, 1, 3, 30, 0, TimeSpan.Zero)), // 23:30 EDT Saturday 31 October
            ClosedAt(new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero)), // 01:30 EDT Sunday 1 November
            ClosedAt(new DateTimeOffset(2026, 11, 2, 4, 30, 0, TimeSpan.Zero)), // 23:30 EST Sunday 1 November
            ClosedAt(new DateTimeOffset(2026, 11, 2, 5, 30, 0, TimeSpan.Zero)), // 00:30 EST Monday 2 November
        };

        var stats = JournalStatsCalculator.Calculate(items, [], NewYork);

        stats.Breakdowns[JournalBreakdownKind.Month].Select(r => (r.Key, r.Label, r.Trades)).Should().Equal(("2026-10", "Oct 2026", 1), ("2026-11", "Nov 2026", 3));
        stats.Breakdowns[JournalBreakdownKind.Weekday].Select(r => (r.Label, r.Trades)).Should().Equal(("Monday", 1), ("Saturday", 1), ("Sunday", 2));

        var utc = JournalStatsCalculator.Calculate(items, [], TimeZoneInfo.Utc);
        utc.Breakdowns[JournalBreakdownKind.Month].Should().ContainSingle().Which.Trades.Should().Be(4);
        utc.Breakdowns[JournalBreakdownKind.Weekday].Select(r => (r.Label, r.Trades)).Should().Equal(("Monday", 2), ("Sunday", 2));
    }

    /// <summary>+200, +100, 0, -50 and -150 in one USD portfolio, R of 2, 1, 0, -0.5 and -1.5, closed in that order.</summary>
    private static List<JournalStatsTrade> Criterion13Trades() =>
        [Closed(102, 0), Closed(101, 1), Closed(100, 2), Closed(99.5m, 3), Closed(98.5m, 4)];

    private static JournalStats Calculate(IReadOnlyList<JournalStatsTrade> trades) => JournalStatsCalculator.Calculate(trades, [], TimeZoneInfo.Utc);

    /// <summary>A long of 100 shares at 100 with a stop at 99 (risk 100, so R = exit - 100), held 60 minutes.</summary>
    private static JournalStatsTrade Closed(
        decimal exit,
        int order,
        bool stop = true,
        Guid? portfolio = null,
        string currency = "USD",
        decimal balance = 25_000m,
        string portfolioName = "Main",
        string? setup = null,
        int? rating = null)
    {
        var trade = new Trade(Owner, portfolio ?? UsdPortfolio, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(100m), setup, null,
            Rating.CreateOptional(rating), T0);
        trade.Buy(100, 100m, order * 120);
        if (stop)
        {
            trade.SetInitialStop(Price.Create(99m), T0);
        }

        trade.Sell(100, exit, order * 120 + 60);
        return Item(trade, portfolio ?? UsdPortfolio, currency, balance, portfolioName);
    }

    private static JournalStatsTrade ClosedAt(DateTimeOffset closedAt)
    {
        var trade = Long();
        trade.AddFill(FillSide.Buy, Quantity.Create(10), Price.Create(100m), 0m, closedAt.AddMinutes(-10), Now);
        trade.AddFill(FillSide.Sell, Quantity.Create(10), Price.Create(101m), 0m, closedAt, Now);
        return Item(trade);
    }

    private static JournalStatsTrade Item(Trade trade, Guid? portfolio = null, string currency = "USD", decimal balance = 25_000m, string portfolioName = "Main") =>
        new(trade, TradeCalculator.Calculate(trade, balance, Now), portfolio ?? UsdPortfolio, portfolioName, currency, balance);
}
