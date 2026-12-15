using TradeJournal.Domain.Common;
using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>
/// Options plan task 3: whole-contract fills, exit by % rounding, fill reasons, expiration checks and Close as expired
/// (criteria 4, 5, 6, 7, 11, 14, 19).
/// </summary>
public sealed class OptionFillTests
{
    /// <summary>2027-01-15 16:00 in New York (EST, UTC-5).</summary>
    private static readonly DateTimeOffset ExpiryClose = new(2027, 1, 15, 21, 0, 0, TimeSpan.Zero);

    /// <summary>A time after the expiration, so nothing the tests add is "in the future".</summary>
    private static readonly DateTimeOffset Later = new(2027, 2, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Criterion_4_a_fractional_number_of_contracts_is_refused()
    {
        var t = LongCall();

        var act = () => t.Buy(1.5m, 5m);

        act.Should().Throw<DomainException>().WithMessage("Contracts must be a whole number.");
        t.Fills.Should().BeEmpty();
        t.Status.Should().Be(TradeStatus.Planned);
    }

    [Fact]
    public void Criterion_4_an_exit_by_percent_rounds_down_to_whole_contracts()
    {
        var t = LongCall();
        t.Buy(3, 5m);

        var exit = t.AddExitByPercent(50m, Price.Create(6m), 0m, T0.AddMinutes(10), Now);

        exit.Quantity.Should().Be(1m);
        t.Status.Should().Be(TradeStatus.Open);
    }

    [Fact]
    public void Criterion_4_an_exit_by_percent_under_one_contract_is_refused()
    {
        var t = LongCall();
        t.Buy(1, 5m);

        var act = () => t.AddExitByPercent(50m, Price.Create(6m), 0m, T0.AddMinutes(10), Now);

        act.Should().Throw<DomainException>().WithMessage("That's less than one contract.");
        t.Fills.Should().ContainSingle();
    }

    [Fact]
    public void Criterion_3_an_exit_of_100_percent_closes_exactly()
    {
        var t = LongCall();
        t.Buy(2, 5m, 0);
        t.Sell(1, 8m, 10);

        var close = t.AddExitByPercent(100m, Price.Create(10m), 0m, T0.AddMinutes(20), Now);

        close.Quantity.Should().Be(1m);
        t.Status.Should().Be(TradeStatus.Closed);
    }

    [Fact]
    public void Editing_an_option_fill_to_a_fraction_is_refused()
    {
        var t = LongCall();
        var fill = t.Buy(2, 5m);

        var act = () => t.EditFill(fill.Id, FillSide.Buy, Quantity.Create(2.5m), Price.Create(5m), null, fill.ExecutedAtUtc, Now);

        act.Should().Throw<DomainException>().WithMessage("Contracts must be a whole number.");
        fill.Quantity.Should().Be(2m);
    }

    [Fact]
    public void Overselling_an_option_names_contracts()
    {
        var t = LongCall();
        t.Buy(3, 5m);

        var act = () => t.Sell(4, 6m, 10);

        var ex = act.Should().Throw<OversellException>().Which;
        ex.Message.Should().Be("You can't sell more than you hold.");
        ex.MessageWithQuantity().Should().Be("You can't sell more than the 3 contracts you hold.");

        var shortPut = ShortPut();
        shortPut.Sell(1, 4m);
        var overBuy = () => shortPut.Buy(2, 3m, 10);
        overBuy.Should().Throw<OversellException>().Which.MessageWithQuantity().Should().Be("You can't buy back more than the 1 contract you're short.");
    }

    [Fact]
    public void Criterion_5_close_as_expired_buys_back_the_whole_position_at_zero_at_4pm_new_york()
    {
        var t = ShortPut();
        t.Sell(1, 4m);

        var fill = t.CloseAsExpired(new DateTimeOffset(2027, 1, 15, 17, 0, 0, TimeSpan.Zero));

        fill.Side.Should().Be(FillSide.Buy);
        fill.Quantity.Should().Be(1m);
        fill.Price.Should().Be(0m);
        fill.Fees.Should().Be(0m);
        fill.Reason.Should().Be(FillReason.Expired);
        fill.ExecutedAtUtc.Should().Be(ExpiryClose);
        t.Status.Should().Be(TradeStatus.Closed);
        t.ClosedAtUtc.Should().Be(ExpiryClose);
    }

    [Fact]
    public void Close_as_expired_works_after_the_expiration_date_too()
    {
        var t = LongCall();
        t.Buy(2, 5m);
        t.Sell(1, 8m, 10);

        var fill = t.CloseAsExpired(Later);

        fill.Side.Should().Be(FillSide.Sell);
        fill.Quantity.Should().Be(1m);
        fill.ExecutedAtUtc.Should().Be(ExpiryClose);
        t.Status.Should().Be(TradeStatus.Closed);
    }

    [Fact]
    public void Criterion_6_close_as_expired_before_the_expiration_date_is_refused()
    {
        var t = ShortPut();
        t.Sell(1, 4m);

        // 2027-01-15 01:00 UTC is still 2027-01-14 in New York.
        var act = () => t.CloseAsExpired(new DateTimeOffset(2027, 1, 15, 1, 0, 0, TimeSpan.Zero));

        act.Should().Throw<DomainException>().WithMessage("This option hasn't expired yet.");
        t.Fills.Should().ContainSingle();
        t.Status.Should().Be(TradeStatus.Open);
    }

    [Fact]
    public void Close_as_expired_needs_an_open_option()
    {
        var planned = () => LongCall().CloseAsExpired(Later);
        planned.Should().Throw<DomainException>().WithMessage("Only an open option can be closed as expired.");

        var stock = Long();
        stock.Buy(10, 100m);
        var onStock = () => stock.CloseAsExpired(Later);
        onStock.Should().Throw<DomainException>().WithMessage("Only an option can expire.");

        var closed = LongCall();
        closed.Buy(1, 5m);
        closed.Sell(1, 6m, 10);
        var twice = () => closed.CloseAsExpired(Later);
        twice.Should().Throw<DomainException>();
    }

    [Fact]
    public void Criterion_6_a_fill_dated_after_the_expiration_date_in_new_york_is_refused()
    {
        var t = LongCall();
        t.Buy(2, 5m);
        var updated = t.UpdatedAtUtc;

        // 2027-01-16 00:00 in New York is 05:00 UTC.
        var nextDay = () => t.AddFill(FillSide.Sell, Quantity.Create(1), Price.Create(6m), 0m, new DateTimeOffset(2027, 1, 16, 5, 0, 0, TimeSpan.Zero), Later);
        var lastMinute = t.AddFill(FillSide.Sell, Quantity.Create(1), Price.Create(6m), 0m, new DateTimeOffset(2027, 1, 16, 4, 59, 0, TimeSpan.Zero), Later);

        nextDay.Should().Throw<DomainException>().WithMessage("This option expired on 15 Jan 2027.");
        lastMinute.Should().NotBeNull("the last minute of the expiration date in New York is still allowed");
        t.UpdatedAtUtc.Should().NotBe(updated);
    }

    [Fact]
    public void The_first_entry_cant_be_dated_after_the_expiration()
    {
        var t = LongCall(expiration: new DateOnly(2026, 12, 4));

        var act = () => t.Buy(1, 5m);

        act.Should().Throw<DomainException>().WithMessage("This option expired on 4 Dec 2026.");
        t.Status.Should().Be(TradeStatus.Planned);
    }

    [Fact]
    public void Criterion_6_an_entry_after_an_expiry_is_refused_and_nothing_changes()
    {
        var t = ShortPut();
        t.Sell(1, 4m);
        t.CloseAsExpired(Later);
        var updated = t.UpdatedAtUtc;

        var afterExpiry = () => t.AddFill(FillSide.Sell, Quantity.Create(1), Price.Create(3m), 0m, ExpiryClose.AddMinutes(30), Later);
        var beforeExpiry = () => t.AddFill(FillSide.Sell, Quantity.Create(1), Price.Create(3m), 0m, ExpiryClose.AddHours(-1), Later);

        afterExpiry.Should().Throw<DomainException>().WithMessage("This option expired worthless*");
        beforeExpiry.Should().Throw<DomainException>().WithMessage("An expiry fill closes the whole position*");
        t.Fills.Should().HaveCount(2);
        t.Status.Should().Be(TradeStatus.Closed);
        t.UpdatedAtUtc.Should().Be(updated);
    }

    [Fact]
    public void An_expiry_fill_cant_be_added_directly_or_edited_but_can_be_deleted()
    {
        var t = ShortPut();
        t.Sell(1, 4m);
        var direct = () => t.AddFill(FillSide.Buy, Quantity.Create(1), Price.Create(1m), 0m, ExpiryClose, Later, FillReason.Expired);
        direct.Should().Throw<DomainException>().WithMessage("Use Close as expired*");

        var expiry = t.CloseAsExpired(Later);
        var edit = () => t.EditFill(expiry.Id, FillSide.Buy, null, Price.Create(1m), null, expiry.ExecutedAtUtc, Later);
        edit.Should().Throw<DomainException>().WithMessage("An expiry fill can't be edited*");

        t.RemoveFill(expiry.Id, Later);
        t.Status.Should().Be(TradeStatus.Open);
    }

    [Fact]
    public void Criterion_7_a_long_option_can_be_exercised()
    {
        var t = LongCall();
        t.Buy(2, 5m);

        var exit = t.AddFill(FillSide.Sell, Quantity.Create(2), Price.Create(12m), 1m, T0.AddDays(5), Now, FillReason.Exercised);

        exit.Reason.Should().Be(FillReason.Exercised);
        t.Status.Should().Be(TradeStatus.Closed);
    }

    [Fact]
    public void Criterion_7_a_short_option_can_be_assigned_and_an_exit_by_percent_keeps_the_reason()
    {
        var t = ShortPut();
        t.Sell(2, 4m);

        var exit = t.AddExitByPercent(100m, Price.Create(7m), 0m, T0.AddDays(5), Now, FillReason.Assigned);

        exit.Reason.Should().Be(FillReason.Assigned);
        t.Status.Should().Be(TradeStatus.Closed);
    }

    [Fact]
    public void Criterion_7_reasons_are_refused_for_the_wrong_direction_side_or_instrument()
    {
        var call = LongCall();
        call.Buy(2, 5m);
        var assignedOnLong = () => call.AddFill(FillSide.Sell, Quantity.Create(1), Price.Create(6m), 0m, T0.AddDays(1), Now, FillReason.Assigned);
        var exercisedEntry = () => call.AddFill(FillSide.Buy, Quantity.Create(1), Price.Create(6m), 0m, T0.AddDays(1), Now, FillReason.Exercised);

        var put = ShortPut();
        put.Sell(1, 4m);
        var exercisedOnShort = () => put.AddFill(FillSide.Buy, Quantity.Create(1), Price.Create(6m), 0m, T0.AddDays(1), Now, FillReason.Exercised);

        var stock = Long();
        stock.Buy(10, 100m);
        var onStock = () => stock.AddFill(FillSide.Sell, Quantity.Create(10), Price.Create(110m), 0m, T0.AddDays(1), Now, FillReason.Exercised);

        assignedOnLong.Should().Throw<DomainException>().WithMessage("Assignment is for options you sold.");
        exercisedEntry.Should().Throw<DomainException>().WithMessage("Exercise and assignment close a position*");
        exercisedOnShort.Should().Throw<DomainException>().WithMessage("Exercise is for options you bought.");
        onStock.Should().Throw<DomainException>().WithMessage("Expired, exercised and assigned are only for options.");
        call.Fills.Should().ContainSingle();
        stock.Fills.Should().ContainSingle();
    }

    [Fact]
    public void An_edit_can_change_the_reason_and_a_null_reason_keeps_it()
    {
        var t = LongCall();
        t.Buy(2, 5m);
        var exit = t.Sell(2, 12m, 10);

        t.EditFill(exit.Id, FillSide.Sell, null, Price.Create(12m), null, exit.ExecutedAtUtc, Now, FillReason.Exercised).Should().BeTrue();
        exit.Reason.Should().Be(FillReason.Exercised);
        t.EditFill(exit.Id, FillSide.Sell, null, Price.Create(12.5m), null, exit.ExecutedAtUtc, Now).Should().BeTrue();
        exit.Reason.Should().Be(FillReason.Exercised);

        var wrong = () => t.EditFill(exit.Id, FillSide.Sell, null, Price.Create(12m), null, exit.ExecutedAtUtc, Now, FillReason.Assigned);
        wrong.Should().Throw<DomainException>().WithMessage("Assignment is for options you sold.");
    }

    [Fact]
    public void Criterion_11_stops_and_targets_are_on_the_premium_side()
    {
        var call = LongCall(plannedEntry: 5m);
        var stopAtEntry = () => call.SetInitialStop(Price.Create(5m), Now);
        var stopAbove = () => call.SetInitialStop(Price.Create(6m), Now);
        stopAtEntry.Should().Throw<DomainException>().WithMessage("For a long trade the initial stop must be below the entry (5).");
        stopAbove.Should().Throw<DomainException>();
        call.SetInitialStop(Price.Create(3m), Now).Should().BeTrue();

        var put = ShortPut(plannedEntry: null);
        put.Sell(1, 4m);
        var stopBelow = () => put.SetInitialStop(Price.Create(3m), Now);
        var targetAbove = () => put.SetTargets([Target(1, 5m, 100m)], 3, Now);
        stopBelow.Should().Throw<DomainException>().WithMessage("For a short trade the initial stop must be above the entry (4).");
        targetAbove.Should().Throw<DomainException>().WithMessage("T1 must be below the entry (4) for a short trade.");
        put.SetInitialStop(Price.Create(8m), Now).Should().BeTrue();
        put.SetTargets([Target(1, 1m, 100m)], 3, Now).Should().BeTrue();
    }

    [Fact]
    public void Criterion_19_an_option_closed_on_a_later_new_york_date_becomes_swing()
    {
        var t = LongCall();
        t.Buy(1, 5m);
        t.AddFill(FillSide.Sell, Quantity.Create(1), Price.Create(6m), 0m, T0.AddDays(1), Now);

        t.Style.Should().Be(TradeStyle.Swing);
        t.StyleSetByUser.Should().BeFalse();

        var setByHand = LongCall(style: TradeStyle.Day);
        setByHand.Buy(1, 5m);
        setByHand.AddFill(FillSide.Sell, Quantity.Create(1), Price.Create(6m), 0m, T0.AddDays(1), Now);
        setByHand.Style.Should().Be(TradeStyle.Day);
    }

    [Fact]
    public void Criterion_14_past_expiration_is_an_open_option_after_its_expiration_date_in_new_york()
    {
        var t = LongCall();
        t.Buy(1, 5m);

        // 2027-01-16 04:59 UTC is 23:59 on 2027-01-15 in New York: the expiration date itself.
        t.IsPastExpiration(new DateTimeOffset(2027, 1, 16, 4, 59, 0, TimeSpan.Zero)).Should().BeFalse();
        t.IsPastExpiration(new DateTimeOffset(2027, 1, 16, 5, 0, 0, TimeSpan.Zero)).Should().BeTrue();

        LongCall().IsPastExpiration(Later).Should().BeFalse("a planned trade isn't open");
        t.Sell(1, 6m, 10);
        t.IsPastExpiration(Later).Should().BeFalse("a closed trade isn't open");

        var stock = Long();
        stock.Buy(1, 100m);
        stock.IsPastExpiration(Later).Should().BeFalse();
    }

    [Fact]
    public void Stock_fills_keep_the_trade_reason_and_their_rules()
    {
        var t = Long();
        var fill = t.Buy(0.5m, 100m);
        fill.Reason.Should().Be(FillReason.Trade);
        t.AddExitByPercent(50m, Price.Create(101m), 0m, T0.AddMinutes(1), Now).Quantity.Should().Be(0.25m);
    }
}
