using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>QA edge cases for <see cref="JournalStatsCalculator"/>: very large values, shorts, breakevens in streaks and empty input.</summary>
public sealed class JournalStatsQaTests
{
    private static readonly Guid Portfolio = Guid.NewGuid();

    [Fact]
    public void The_largest_allowed_trades_add_up_without_overflow()
    {
        // 1,000,000,000 shares at 10,000,000 is the largest fill the domain accepts: a notional of 10^16 per trade.
        var trades = Enumerable.Range(0, 50).Select(i =>
        {
            var trade = Long(plannedEntry: 5_000_000m);
            trade.Buy(Quantity.Max, 5_000_000m, i * 10, fees: Fees.Max);
            trade.SetInitialStop(Price.Create(4_000_000m), T0);
            trade.Sell(Quantity.Max, i % 2 == 0 ? Price.Max : 1m, i * 10 + 5, fees: Fees.Max);
            return Item(trade);
        }).ToList();

        var act = () => JournalStatsCalculator.Calculate(trades, [], TimeZoneInfo.Utc);

        var stats = act.Should().NotThrow().Subject;
        stats.Trades.Should().Be(50);
        stats.Wins.Should().Be(25);
        stats.Losses.Should().Be(25);
        var usd = stats.Currencies.Should().ContainSingle().Subject;
        usd.Fees.Should().Be(100m * Fees.Max);
        usd.ProfitFactor.Should().NotBeNull().And.BeGreaterThan(0m);
        stats.TotalR.Should().NotBeNull();
        stats.MaxDrawdownR.Should().BeGreaterThan(0m);
    }

    [Fact]
    public void A_short_counts_as_a_win_when_it_is_bought_back_lower()
    {
        var trade = Short(plannedEntry: 50m);
        trade.Sell(100, 50m);
        trade.SetInitialStop(Price.Create(55m), T0);
        trade.Buy(100, 40m, 30);

        var stats = JournalStatsCalculator.Calculate([Item(trade)], [], TimeZoneInfo.Utc);

        stats.Wins.Should().Be(1);
        stats.TotalR.Should().Be(2m, "a 10 point gain on a 5 point risk is 2R");
        stats.Currencies.Single().NetPnl.Should().Be(1_000m);
    }

    [Fact]
    public void A_breakeven_ends_both_streaks()
    {
        // Win, win, breakeven, win, loss, breakeven, loss: neither streak runs through a breakeven.
        decimal[] exits = [101m, 101m, 100m, 101m, 99m, 100m, 99m];
        var trades = exits.Select((exit, i) =>
        {
            var trade = Long();
            trade.Buy(10, 100m, i * 10);
            trade.Sell(10, exit, i * 10 + 5);
            return Item(trade);
        }).ToList();

        var stats = JournalStatsCalculator.Calculate(trades, [], TimeZoneInfo.Utc);

        stats.LongestWinStreak.Should().Be(2);
        stats.LongestLossStreak.Should().Be(1);
        stats.Breakevens.Should().Be(2);
    }

    [Fact]
    public void No_trades_give_empty_breakdowns_and_seven_empty_buckets()
    {
        var stats = JournalStatsCalculator.Calculate([], [], TimeZoneInfo.Utc);

        stats.Trades.Should().Be(0);
        stats.WinRate.Should().BeNull();
        stats.MaxDrawdownR.Should().BeNull();
        stats.RDistribution.Should().HaveCount(7).And.OnlyContain(b => b.Count == 0);
        stats.Breakdowns.Values.Should().OnlyContain(rows => rows.Count == 0);
        stats.Currencies.Should().BeEmpty();
    }

    private static JournalStatsTrade Item(Trade trade) =>
        new(trade, TradeCalculator.Calculate(trade, 25_000m, Now), Portfolio, "Main", "USD", 25_000m);
}
