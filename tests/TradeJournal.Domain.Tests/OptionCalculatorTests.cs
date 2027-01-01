using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>
/// Options plan task 4: TradeCalculator with the multiplier, notional % and days to expiration, and the stock figures
/// unchanged with a multiplier of 1 (criteria 2, 3, 5, 10, 15).
/// </summary>
public sealed class OptionCalculatorTests
{
    private const decimal Balance = 25_000m;

    private static Trade CriterionOneCall()
    {
        var t = LongCall(plannedEntry: 5m);
        t.SetInitialStop(Price.Create(3m), T0);
        t.SetTargets([Target(1, 8m, 50m), Target(2, 10m, 50m)], 3, T0);
        return t;
    }

    [Fact]
    public void Criterion_2_buying_2_contracts_at_5()
    {
        var t = CriterionOneCall();
        t.Buy(2, 5m);

        var m = TradeCalculator.Calculate(t, Balance, Now);

        t.Status.Should().Be(TradeStatus.Open);
        m.OpenQuantity.Should().Be(2m);
        m.AverageEntry.Should().Be(5m);
        m.TotalEntryCost.Should().Be(1_000m);
        m.InitialRisk.Should().Be(400m);
        m.RiskPercent.Should().Be(1.6m);
        m.PositionSizePercent.Should().Be(4m);
        m.NotionalPercent.Should().Be(160m);
        m.Targets.Select(x => x.PlannedR).Should().Equal(1.5m, 2.5m);
    }

    [Fact]
    public void Criterion_3_selling_1_at_8_then_the_rest_at_10()
    {
        var t = CriterionOneCall();
        t.Buy(2, 5m, 0);
        t.Sell(1, 8m, 10);
        t.AddExitByPercent(100m, Price.Create(10m), 0m, T0.AddMinutes(20), Now);

        var m = TradeCalculator.Calculate(t, Balance, Now);

        t.Status.Should().Be(TradeStatus.Closed);
        m.OpenQuantity.Should().Be(0m);
        m.AverageExit.Should().Be(9m);
        m.GrossPnl.Should().Be(800m);
        m.NetPnl.Should().Be(800m);
        m.PnlPercent.Should().Be(80m);
        m.AccountPercent.Should().Be(3.2m);
        m.RMultiple.Should().Be(2m);
        m.HoldingTime.Should().Be(TimeSpan.FromMinutes(20));
    }

    [Fact]
    public void Criterion_5_a_short_put_that_expires_worthless()
    {
        var t = ShortPut(plannedEntry: null);
        t.Sell(1, 4m);
        t.SetInitialStop(Price.Create(8m), T0);
        t.CloseAsExpired(new DateTimeOffset(2027, 1, 16, 0, 0, 0, TimeSpan.Zero));

        var m = TradeCalculator.Calculate(t, Balance, Now);

        m.AverageEntry.Should().Be(4m);
        m.AverageExit.Should().Be(0m);
        m.TotalEntryCost.Should().Be(400m);
        m.GrossPnl.Should().Be(400m);
        m.NetPnl.Should().Be(400m);
        m.InitialRisk.Should().Be(400m);
        m.RMultiple.Should().Be(1m);
        m.PnlPercent.Should().Be(100m);
        m.NotionalPercent.Should().Be(500m * 100m * 1m / Balance * 100m);
    }

    [Fact]
    public void Fees_are_dollars_and_are_not_multiplied()
    {
        var t = LongCall();
        t.Buy(2, 5m, 0, fees: 1.3m);
        t.Sell(2, 6m, 10, fees: 1.3m);

        var m = TradeCalculator.Calculate(t, Balance, Now);

        m.GrossPnl.Should().Be(200m);
        m.TotalFees.Should().Be(2.6m);
        m.NetPnl.Should().Be(197.4m);
        m.PnlPercent.Should().Be(197.4m / 1_000m * 100m);
    }

    [Theory]
    [InlineData(1, 10, "100")]
    [InlineData(10, 10, "1000")]
    [InlineData(100, 3, "3000")]
    public void Dollar_figures_scale_with_the_multiplier_and_prices_dont(int multiplier, int contracts, string expectedCost)
    {
        var t = LongCall(multiplier: multiplier);
        t.Buy(contracts, 10m);
        t.Sell(contracts, 11m, 10);

        var m = TradeCalculator.Calculate(t, Balance, Now);

        m.AverageEntry.Should().Be(10m);
        m.AverageExit.Should().Be(11m);
        m.TotalEntryCost.Should().Be(decimal.Parse(expectedCost, System.Globalization.CultureInfo.InvariantCulture));
        m.GrossPnl.Should().Be(contracts * multiplier * 1m);
        m.PnlPercent.Should().Be(10m);
    }

    [Fact]
    public void Criterion_15_days_to_expiration_at_entry_counts_from_the_new_york_date_of_the_first_buy()
    {
        var t = LongCall();

        // 2026-12-15 03:00 UTC is 2026-12-14 22:00 in New York.
        t.AddFill(FillSide.Buy, Quantity.Create(1), Price.Create(5m), 0m, new DateTimeOffset(2026, 12, 15, 3, 0, 0, TimeSpan.Zero), Now);

        TradeCalculator.Calculate(t, Balance, Now).DaysToExpirationAtEntry.Should().Be(32);
    }

    [Fact]
    public void Ui_fixes_3_days_to_expiration_on_an_open_option_counts_the_days_left_from_today_in_new_york()
    {
        var t = LongCall();
        t.AddFill(FillSide.Buy, Quantity.Create(1), Price.Create(5m), 0m, new DateTimeOffset(2026, 12, 15, 3, 0, 0, TimeSpan.Zero), Now);

        // 2027-01-08 04:30 UTC is still 2027-01-07 in New York: 8 days left to 2027-01-15.
        var m = TradeCalculator.Calculate(t, Balance, new DateTimeOffset(2027, 1, 8, 4, 30, 0, TimeSpan.Zero));

        m.DaysToExpiration.Should().Be(8);
        m.DaysToExpirationAtEntry.Should().Be(32);
    }

    [Fact]
    public void Ui_fixes_3_days_to_expiration_on_a_closed_option_counts_from_the_close_date()
    {
        var t = LongCall();
        t.AddFill(FillSide.Buy, Quantity.Create(1), Price.Create(5m), 0m, new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero), Now);
        t.AddFill(FillSide.Sell, Quantity.Create(1), Price.Create(6m), 0m, new DateTimeOffset(2026, 12, 31, 15, 0, 0, TimeSpan.Zero), Now);

        TradeCalculator.Calculate(t, Balance, new DateTimeOffset(2027, 3, 1, 15, 0, 0, TimeSpan.Zero)).DaysToExpiration.Should().Be(15);
    }

    [Fact]
    public void Ui_fixes_4_days_to_expiration_goes_negative_past_the_expiration()
    {
        var t = LongCall();
        t.AddFill(FillSide.Buy, Quantity.Create(1), Price.Create(5m), 0m, new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero), Now);

        TradeCalculator.Calculate(t, Balance, new DateTimeOffset(2027, 1, 18, 15, 0, 0, TimeSpan.Zero)).DaysToExpiration.Should().Be(-3);
    }

    [Fact]
    public void Days_to_expiration_while_planned_counts_from_today_in_new_york()
    {
        var t = LongCall();
        var today = new DateTimeOffset(2026, 12, 20, 15, 0, 0, TimeSpan.Zero);

        var m = TradeCalculator.Calculate(t, Balance, today);

        m.DaysToExpiration.Should().Be(26);
        m.NotionalPercent.Should().BeNull("there are no contracts yet");
    }

    [Fact]
    public void Criterion_10_stock_figures_are_unchanged_and_have_no_option_figures()
    {
        var t = Long();
        t.SetInitialStop(Price.Create(95m), T0);
        t.Buy(100, 100m, 0, fees: 1m);
        t.Sell(100, 110m, 10, fees: 1m);

        var m = TradeCalculator.Calculate(t, Balance, Now);

        t.Multiplier.Should().Be(1);
        m.TotalEntryCost.Should().Be(10_000m);
        m.GrossPnl.Should().Be(1_000m);
        m.NetPnl.Should().Be(998m);
        m.InitialRisk.Should().Be(500m);
        m.RMultiple.Should().Be(998m / 500m);
        m.RiskPercent.Should().Be(2m);
        m.PositionSizePercent.Should().Be(40m);
        m.NotionalPercent.Should().BeNull();
        m.DaysToExpiration.Should().BeNull();
    }

    [Fact]
    public void The_preview_scales_risk_and_size_by_the_multiplier_and_adds_notional()
    {
        var option = TradeCalculator.Preview(5m, 3m, [(1, 8m, 50m)], 2m, 5m, Balance, multiplier: 100, strike: 200m);
        option.RiskPercent.Should().Be(1.6m);
        option.PositionSizePercent.Should().Be(4m);
        option.NotionalPercent.Should().Be(160m);
        option.Targets.Single().PlannedR.Should().Be(1.5m);

        var stock = TradeCalculator.Preview(100m, 95m, [], 100m, 100m, Balance);
        stock.RiskPercent.Should().Be(2m);
        stock.PositionSizePercent.Should().Be(40m);
        stock.NotionalPercent.Should().BeNull();
    }
}
