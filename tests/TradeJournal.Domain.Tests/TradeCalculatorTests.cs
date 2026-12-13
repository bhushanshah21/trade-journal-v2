using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>Plan task 5: every TradeCalculator formula, long and short, with and without a stop, open and closed (criteria 6, 7, 9, 10).</summary>
public sealed class TradeCalculatorTests
{
    private const decimal Balance = 25_000m;

    [Fact]
    public void A_planned_trade_has_no_figures_but_shows_target_r()
    {
        var t = Long(plannedEntry: 100m);
        t.SetInitialStop(Price.Create(95m), T0);
        t.SetTargets([Target(1, 110m, 50m), Target(2, 120m, 50m)], 3, T0);

        var m = TradeCalculator.Calculate(t, Balance, Now);

        m.HasFills.Should().BeFalse();
        m.AverageEntry.Should().BeNull();
        m.PnlPercent.Should().BeNull();
        m.AccountPercent.Should().BeNull();
        m.RMultiple.Should().BeNull();
        m.RiskPercent.Should().BeNull();
        m.PositionSizePercent.Should().BeNull();
        m.HoldingTime.Should().BeNull();
        m.Targets.Select(x => x.PlannedR).Should().Equal(2m, 4m);
    }

    [Fact]
    public void Criterion_6_scale_in_and_partial_exit()
    {
        var t = Long();
        t.Buy(100, 100m, 0);
        t.Buy(100, 110m, 10);
        t.Sell(50, 120m, 20);

        var m = TradeCalculator.Calculate(t, Balance, Now);

        m.AverageEntry.Should().Be(105m);
        m.GrossPnl.Should().Be(750m);
        m.OpenQuantity.Should().Be(150m);
        m.AverageExit.Should().Be(120m);
        m.HoldingTime.Should().Be(Now - T0, "an open trade's holding time runs to now");
    }

    [Fact]
    public void Criterion_7_close_by_percent()
    {
        var t = Long();
        t.Buy(100, 100m, 0, fees: 1m);
        t.Buy(100, 110m, 10, fees: 1m);
        t.Sell(50, 120m, 20, fees: 1m);
        t.AddExitByPercent(100m, Price.Create(115m), 1m, T0.AddMinutes(30), Now);

        var m = TradeCalculator.Calculate(t, Balance, Now);

        m.OpenQuantity.Should().Be(0m);
        m.AverageExit.Should().Be(116.25m);
        m.GrossPnl.Should().Be(2_250m);
        m.TotalFees.Should().Be(4m);
        m.NetPnl.Should().Be(2_246m);
        m.TotalEntryCost.Should().Be(21_000m);
        m.PnlPercent.Should().Be(2_246m / 21_000m * 100m);
        m.AccountPercent.Should().Be(2_246m / 25_000m * 100m);
        m.HoldingTime.Should().Be(TimeSpan.FromMinutes(30));
    }

    [Fact]
    public void Criterion_9_short_trade()
    {
        var t = Short(plannedEntry: 50m);
        t.SetInitialStop(Price.Create(55m), T0);
        t.Sell(100, 50m, 0, fees: 1m);
        t.Buy(100, 45m, 10, fees: 1m);

        var m = TradeCalculator.Calculate(t, Balance, Now);

        t.Status.Should().Be(TradeStatus.Closed);
        m.GrossPnl.Should().Be(500m);
        m.NetPnl.Should().Be(498m);
        m.InitialRisk.Should().Be(500m);
        m.RMultiple.Should().Be(498m / 500m);
        m.RMultiple.Should().BeApproximately(1.0m, 0.01m);
    }

    [Fact]
    public void A_losing_short_is_negative()
    {
        var t = Short(plannedEntry: 50m);
        t.Sell(100, 50m, 0);
        t.Buy(100, 52m, 10);
        TradeCalculator.Calculate(t, Balance, Now).NetPnl.Should().Be(-200m);
    }

    [Fact]
    public void Criterion_10_risk_size_and_r()
    {
        var t = Long(plannedEntry: 100m);
        t.SetInitialStop(Price.Create(95m), T0);
        t.Buy(100, 100m, 0);
        t.Sell(100, 110m, 10);

        var m = TradeCalculator.Calculate(t, Balance, Now);

        m.InitialRisk.Should().Be(500m);
        m.RiskPercent.Should().Be(2.00m);
        m.PositionSizePercent.Should().Be(40.00m);
        m.NetPnl.Should().Be(1_000m);
        m.RMultiple.Should().Be(2.0m);
    }

    [Fact]
    public void Without_a_stop_r_and_risk_are_null()
    {
        var t = Long();
        t.Buy(100, 100m, 0);
        var m = TradeCalculator.Calculate(t, Balance, Now);
        m.HasStop.Should().BeFalse();
        m.InitialRisk.Should().BeNull();
        m.RMultiple.Should().BeNull();
        m.RiskPercent.Should().BeNull();
        m.PositionSizePercent.Should().Be(40m);
    }

    [Fact]
    public void R_uses_the_initial_stop_not_a_later_move()
    {
        var t = Long();
        t.SetInitialStop(Price.Create(95m), T0);
        t.Buy(100, 100m, 0);
        t.MoveStop(Price.Create(102m), T0.AddMinutes(1));
        t.Sell(100, 110m, 10);

        var m = TradeCalculator.Calculate(t, Balance, Now);

        m.InitialStop.Should().Be(95m);
        m.ActiveStop.Should().Be(102m);
        m.RMultiple.Should().Be(2m);
    }

    [Fact]
    public void A_zero_or_missing_balance_leaves_the_account_figures_null()
    {
        var t = Long();
        t.SetInitialStop(Price.Create(95m), T0);
        t.Buy(100, 100m, 0);
        foreach (var balance in new decimal?[] { null, 0m })
        {
            var m = TradeCalculator.Calculate(t, balance, Now);
            m.AccountPercent.Should().BeNull();
            m.RiskPercent.Should().BeNull();
            m.PositionSizePercent.Should().BeNull();
            m.InitialRisk.Should().Be(500m);
        }
    }

    [Fact]
    public void Average_cost_after_a_partial_exit_and_another_entry()
    {
        var t = Long();
        t.Buy(100, 100m, 0);
        t.Sell(50, 110m, 10);     // realises 500 at average 100
        t.Buy(50, 130m, 20);      // position 100 at average (50x100 + 50x130) / 100 = 115
        t.Sell(100, 120m, 30);    // realises 500

        var m = TradeCalculator.Calculate(t, Balance, Now);

        m.GrossPnl.Should().Be(1_000m);
        m.AverageEntry.Should().Be((100m * 100m + 50m * 130m) / 150m);
        m.GrossPnl.Should().Be(m.AverageExit!.Value * 150m - m.TotalEntryCost, "a closed trade's gross equals exits minus entries");
    }

    [Fact]
    public void Very_large_values_stay_exact_in_decimal()
    {
        var t = Long(plannedEntry: 10_000_000m);
        t.Buy(1_000_000_000m, 10_000_000m, 0);
        t.Sell(1_000_000_000m, 9_999_999.9999m, 10);

        var m = TradeCalculator.Calculate(t, 1_000_000_000m, Now);

        m.TotalEntryCost.Should().Be(10_000_000_000_000_000m);
        m.GrossPnl.Should().Be(-100_000m);
    }

    [Fact]
    public void Preview_gives_only_percentages_and_r()
    {
        var p = TradeCalculator.Preview(100m, 95m, [(1, 110m, 50m)], 100m, 100m, Balance);
        p.RiskPercent.Should().Be(2m);
        p.PositionSizePercent.Should().Be(40m);
        p.Targets.Should().ContainSingle().Which.PlannedR.Should().Be(2m);

        var noFill = TradeCalculator.Preview(100m, 95m, [(1, 110m, 50m)], null, null, Balance);
        noFill.RiskPercent.Should().BeNull();
        noFill.PositionSizePercent.Should().BeNull();
    }

    [Theory]
    [InlineData(110, 100, 95, 2)]
    [InlineData(40, 50, 55, 2)]
    [InlineData(105, 100, 95, 1)]
    public void Planned_r_is_positive_on_the_winning_side_for_both_directions(decimal target, decimal entry, decimal stop, decimal expected) =>
        TradeCalculator.PlannedR(target, entry, stop).Should().Be(expected);
}
