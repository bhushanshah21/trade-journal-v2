using TradeJournal.Domain.Common;
using TradeJournal.Domain.Dashboard;
using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>Dashboard plan task 1: exposure and open risk (criteria 6 to 10).</summary>
public sealed class OpenPositionCalculatorTests
{
    private static OpenPosition Position(Trade trade, decimal? balance = 10_000m) =>
        OpenPositionCalculator.Calculate(trade, TradeCalculator.Calculate(trade, balance, Now), balance);

    [Fact]
    public void Criterion_6_a_long_risks_the_distance_to_its_stop()
    {
        var trade = Long(50m);
        trade.Buy(100, 50m);
        trade.SetInitialStop(Price.Create(48m), Now);

        Position(trade).Should().Be(new OpenPosition(100m, 5_000m, 50m, 200m, 2m, RiskFree: false, HasStop: true));
    }

    [Fact]
    public void Criterion_7_a_short_uses_the_active_stop_and_is_risk_free_once_it_passes_the_entry()
    {
        var trade = Short(100m);
        trade.Sell(10, 100m);
        trade.SetInitialStop(Price.Create(105m), Now);
        Position(trade).Should().BeEquivalentTo(new { OpenRisk = 50m, OpenRiskPercent = 0.5m, RiskFree = false });

        trade.MoveStop(Price.Create(98m), Now);

        Position(trade).Should().BeEquivalentTo(new { OpenRisk = 0m, OpenRiskPercent = 0m, RiskFree = true, HasStop = true });
    }

    [Theory]
    [InlineData(50)]
    [InlineData(53)]
    public void A_long_with_its_stop_at_or_past_the_entry_is_risk_free(int stop)
    {
        var trade = Long(50m);
        trade.Buy(100, 50m);
        trade.SetInitialStop(Price.Create(48m), Now);
        trade.MoveStop(Price.Create(stop), Now);

        Position(trade).Should().BeEquivalentTo(new { OpenRisk = 0m, RiskFree = true });
    }

    [Fact]
    public void Criterion_8_an_option_is_scaled_by_its_multiplier()
    {
        var trade = LongCall(3m);
        trade.Buy(2, 3m);
        trade.SetInitialStop(Price.Create(1.5m), Now);

        Position(trade).Should().BeEquivalentTo(new { Exposure = 600m, ExposurePercent = 6m, OpenRisk = 300m, OpenRiskPercent = 3m });
    }

    [Fact]
    public void Criterion_9_exposure_counts_only_what_is_still_held()
    {
        var trade = Long(50m);
        trade.Buy(100, 50m);
        trade.Sell(60, 55m, minutes: 5);

        Position(trade).Should().BeEquivalentTo(new { OpenQuantity = 40m, Exposure = 2_000m, ExposurePercent = 20m });
    }

    [Fact]
    public void Criterion_10_without_a_stop_there_is_no_risk_figure()
    {
        var trade = Long(50m);
        trade.Buy(100, 50m);

        Position(trade).Should().BeEquivalentTo(new { OpenRisk = (decimal?)null, OpenRiskPercent = (decimal?)null, RiskFree = false, HasStop = false });
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void Without_a_usable_starting_balance_the_percentages_are_empty(int? balance)
    {
        var trade = Long(50m);
        trade.Buy(100, 50m);
        trade.SetInitialStop(Price.Create(48m), Now);

        Position(trade, balance).Should().BeEquivalentTo(
            new { Exposure = 5_000m, OpenRisk = 200m, ExposurePercent = (decimal?)null, OpenRiskPercent = (decimal?)null });
    }

    [Fact]
    public void Planned_and_closed_trades_are_refused()
    {
        var closed = Long(50m);
        closed.Buy(100, 50m);
        closed.Sell(100, 55m, minutes: 5);

        foreach (var trade in new[] { Long(), closed })
        {
            FluentActions.Invoking(() => Position(trade)).Should().Throw<DomainException>().WithMessage(OpenPositionCalculator.NotOpenMessage);
        }
    }
}
