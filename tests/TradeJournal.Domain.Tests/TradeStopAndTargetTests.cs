using TradeJournal.Domain.Common;
using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>Plan task 4: stop history and targets (acceptance criteria 3, 4, 10, 11, 12).</summary>
public sealed class TradeStopAndTargetTests
{
    [Fact]
    public void Stop_history_keeps_the_initial_stop_and_every_move_and_undo_removes_the_latest()
    {
        var t = Long();
        t.Buy(100, 100m);
        t.SetInitialStop(Price.Create(95m), T0.AddMinutes(1)).Should().BeTrue();
        t.MoveStop(Price.Create(98m), T0.AddMinutes(2));
        t.MoveStop(Price.Create(102m), T0.AddMinutes(3));

        t.Stops.Select(s => (s.Price, s.IsInitial, s.SetAtUtc)).Should().Equal(
            (95m, true, T0.AddMinutes(1)), (98m, false, T0.AddMinutes(2)), (102m, false, T0.AddMinutes(3)));
        t.ActiveStop!.Price.Should().Be(102m);
        t.InitialStop!.Price.Should().Be(95m);
        t.Stops.Should().OnlyContain(s => s.OwnerUserId == Owner && s.TradeId == t.Id);

        t.UndoLastStopMove(T0.AddMinutes(4));
        t.ActiveStop!.Price.Should().Be(98m);
        t.UndoLastStopMove(T0.AddMinutes(5));
        t.ActiveStop!.Price.Should().Be(95m);

        var undo = () => t.UndoLastStopMove(T0.AddMinutes(6));
        undo.Should().Throw<DomainException>().WithMessage("There's no stop move to undo.");
    }

    [Theory]
    [InlineData(100)]
    [InlineData(101)]
    public void A_long_initial_stop_at_or_above_the_planned_entry_is_refused(decimal stop)
    {
        var t = Long(plannedEntry: 100m);
        var act = () => t.SetInitialStop(Price.Create(stop), Now);
        act.Should().Throw<DomainException>().WithMessage("For a long trade the initial stop must be below the entry (100).");
        t.Stops.Should().BeEmpty();
    }

    [Fact]
    public void A_later_move_above_the_entry_is_accepted()
    {
        var t = Long(plannedEntry: 100m);
        t.SetInitialStop(Price.Create(95m), Now);
        t.MoveStop(Price.Create(105m), Now).Price.Should().Be(105m);
    }

    [Fact]
    public void A_short_initial_stop_must_be_above_the_entry()
    {
        var t = Short(plannedEntry: 50m);
        var below = () => t.SetInitialStop(Price.Create(49m), Now);
        below.Should().Throw<DomainException>().WithMessage("For a short trade the initial stop must be above the entry (50).");
        t.SetInitialStop(Price.Create(55m), Now).Should().BeTrue();
    }

    [Fact]
    public void Without_a_planned_entry_the_first_entry_fill_is_the_reference()
    {
        var t = Long(plannedEntry: null);
        var noReference = () => t.SetInitialStop(Price.Create(95m), Now);
        noReference.Should().Throw<DomainException>().WithMessage("Add a planned entry or a first fill before setting a stop.");

        t.Buy(10, 100m);
        t.ReferenceEntryPrice.Should().Be(100m);
        var wrongSide = () => t.SetInitialStop(Price.Create(100m), Now);
        wrongSide.Should().Throw<DomainException>();
        t.SetInitialStop(Price.Create(95m), Now).Should().BeTrue();
    }

    [Fact]
    public void Correcting_the_initial_stop_changes_its_price_and_clearing_removes_every_row()
    {
        var t = Long();
        t.SetInitialStop(Price.Create(95m), T0);
        t.MoveStop(Price.Create(97m), T0.AddMinutes(1));

        t.SetInitialStop(Price.Create(94m), T0.AddMinutes(2)).Should().BeTrue();
        t.SetInitialStop(Price.Create(94m), T0.AddMinutes(3)).Should().BeFalse();
        t.Stops.Select(s => s.Price).Should().Equal(94m, 97m);
        t.InitialStop!.SetAtUtc.Should().Be(T0);

        t.SetInitialStop(null, T0.AddMinutes(4)).Should().BeTrue();
        t.Stops.Should().BeEmpty();
        t.ClearStop(T0.AddMinutes(5)).Should().BeFalse();
    }

    [Fact]
    public void A_move_needs_an_initial_stop()
    {
        var act = () => Long().MoveStop(Price.Create(99m), Now);
        act.Should().Throw<DomainException>().WithMessage("Set an initial stop before moving it.");
    }

    [Fact]
    public void Targets_are_stored_by_number_and_blank_rows_are_skipped()
    {
        var t = Long();
        t.SetTargets([Target(1, 110m, 50m), Target(2, 120m, 50m), Target(3, null, null)], 3, Now).Should().BeTrue();

        t.Targets.Select(x => (x.Number, x.Price, x.Percent)).Should().Equal((1, 110m, 50m), (2, 120m, 50m));
        t.Targets.Should().OnlyContain(x => x.OwnerUserId == Owner);
        t.SetTargets([Target(1, 110m, 50m), Target(2, 120m, 50m)], 3, Now).Should().BeFalse();
    }

    [Fact]
    public void Setting_targets_updates_changed_rows_adds_new_ones_and_removes_missing_ones()
    {
        var t = Long();
        t.SetTargets([Target(1, 110m, 50m), Target(2, 120m, 50m)], 3, Now);
        var t1 = t.Targets[0];

        t.SetTargets([Target(1, 111m, 40m), Target(3, 130m, 20m)], 3, Now).Should().BeTrue();

        t.Targets.Select(x => x.Number).Should().Equal(1, 3);
        t.Targets[0].Should().BeSameAs(t1);
        t1.Price.Should().Be(111m);
    }

    public static TheoryData<TargetInput[], string> BadTargets => new()
    {
        { [Target(1, 110m, 60m), Target(2, 120m, 50m)], "Target %s add up to 110%, which is more than 100%." },
        { [Target(1, 110m, null)], "T1 needs both a price and a %." },
        { [Target(2, null, 20m)], "T2 needs both a price and a %." },
        { [Target(1, 95m, 50m)], "T1 must be above the entry (100) for a long trade." },
        { [Target(1, 100m, 50m)], "T1 must be above the entry (100) for a long trade." },
        { [Target(4, 130m, 10m)], "This trade can have at most 3 targets." },
        { [Target(1, 110m, 10m), Target(1, 120m, 10m)], "Each target number can only be used once." },
    };

    [Theory]
    [MemberData(nameof(BadTargets))]
    public void Bad_targets_are_refused_and_nothing_changes(TargetInput[] rows, string message)
    {
        var t = Long();
        t.SetTargets([Target(1, 105m, 10m)], 3, T0);
        var updated = t.UpdatedAtUtc;

        var act = () => t.SetTargets(rows, 3, Now);

        act.Should().Throw<DomainException>().WithMessage(message);
        t.Targets.Should().ContainSingle().Which.Price.Should().Be(105m);
        t.UpdatedAtUtc.Should().Be(updated);
    }

    [Fact]
    public void Short_targets_must_be_below_the_entry()
    {
        var t = Short(plannedEntry: 50m);
        var above = () => t.SetTargets([Target(1, 55m, 50m)], 3, Now);
        above.Should().Throw<DomainException>().WithMessage("T1 must be below the entry (50) for a short trade.");
        t.SetTargets([Target(1, 45m, 50m)], 3, Now).Should().BeTrue();
    }

    [Fact]
    public void A_lowered_setting_keeps_and_allows_editing_the_rows_a_trade_already_has()
    {
        var t = Long();
        var five = Enumerable.Range(1, 5).Select(n => Target(n, 100m + n, 20m)).ToArray();
        t.SetTargets(five, 5, T0);

        t.AllowedTargetRows(3).Should().Be(5);
        t.TargetRowsInUse.Should().Be(5);
        t.SetTargets(five.Select(r => r with { Price = Price.Create(r.Price!.Value + 1) }).ToArray(), 3, Now).Should().BeTrue();
        t.Targets.Should().HaveCount(5);

        var six = () => t.SetTargets([.. five, Target(6, 200m, 0.01m)], 3, Now);
        six.Should().Throw<DomainException>().WithMessage("This trade can have at most 5 targets.");

        Long().AllowedTargetRows(3).Should().Be(3);
    }

    [Fact]
    public void A_planned_entry_change_that_puts_the_stop_or_a_target_on_the_wrong_side_is_refused()
    {
        var t = Long(plannedEntry: 100m);
        t.SetInitialStop(Price.Create(95m), T0);
        t.SetTargets([Target(1, 110m, 50m)], 3, T0);

        var belowStop = () => t.EditDetails(null, Price.Create(94m), null, null, null, Now);
        var aboveTarget = () => t.EditDetails(null, Price.Create(111m), null, null, null, Now);

        belowStop.Should().Throw<DomainException>();
        aboveTarget.Should().Throw<DomainException>();
        t.PlannedEntryPrice.Should().Be(100m);
        t.EditDetails(null, Price.Create(101m), null, null, null, Now).Should().BeTrue();
    }
}
