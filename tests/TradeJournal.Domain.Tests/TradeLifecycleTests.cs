using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;
using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>Plan tasks 2 and 3: trade creation, fills, derived status, edits and deletes (acceptance criteria 5 to 9, 14, 15, 18, 20).</summary>
public sealed class TradeLifecycleTests
{
    [Fact]
    public void A_new_trade_is_planned_with_its_values()
    {
        var t = new Trade(Owner, PortfolioId, Symbol.Create(" aapl "), TradeDirection.Long, null, Price.Create(100m), " Breakout ", "Notes", Rating.Create(4), T0);

        t.Id.Version.Should().Be(7);
        t.OwnerUserId.Should().Be(Owner);
        t.PortfolioId.Should().Be(PortfolioId);
        t.Instrument.Should().Be(InstrumentType.Stock);
        t.Symbol.Should().Be("AAPL");
        t.Direction.Should().Be(TradeDirection.Long);
        t.Style.Should().Be(TradeStyle.Day);
        t.StyleSetByUser.Should().BeFalse();
        t.Status.Should().Be(TradeStatus.Planned);
        t.PlannedEntryPrice.Should().Be(100m);
        t.Setup.Should().Be("Breakout");
        t.Rating.Should().Be(4);
        t.Fills.Should().BeEmpty();
        t.OpenedAtUtc.Should().BeNull();
        t.CreatedAtUtc.Should().Be(T0);
    }

    [Fact]
    public void Owner_and_portfolio_are_required()
    {
        var noOwner = () => new Trade(Guid.Empty, PortfolioId, Symbol.Create("A"), TradeDirection.Long, null, null, null, null, null, T0);
        var noPortfolio = () => new Trade(Owner, Guid.Empty, Symbol.Create("A"), TradeDirection.Long, null, null, null, null, null, T0);
        noOwner.Should().Throw<DomainException>();
        noPortfolio.Should().Throw<DomainException>();
    }

    [Fact]
    public void A_first_buy_opens_a_long_and_copies_the_owner_to_the_fill()
    {
        var t = Long();
        var fill = t.Buy(100, 100m, fees: 1m);

        t.Status.Should().Be(TradeStatus.Open);
        t.OpenedAtUtc.Should().Be(T0);
        t.UpdatedAtUtc.Should().Be(Now);
        fill.OwnerUserId.Should().Be(Owner);
        fill.TradeId.Should().Be(t.Id);
        fill.Sequence.Should().Be(1);
        TradeCalculator.Calculate(t, 25_000m, Now).OpenQuantity.Should().Be(100m);
    }

    [Fact]
    public void Scale_in_partial_exit_and_close_by_percent()
    {
        var t = Long();
        t.Buy(100, 100m, 0);
        t.Buy(100, 110m, 10);
        t.Sell(50, 120m, 20);
        t.Status.Should().Be(TradeStatus.Open);

        var close = t.AddExitByPercent(100m, Price.Create(115m), 0m, T0.AddMinutes(30), Now);

        close.Quantity.Should().Be(150m);
        close.Side.Should().Be(FillSide.Sell);
        t.Status.Should().Be(TradeStatus.Closed);
        t.ClosedAtUtc.Should().Be(T0.AddMinutes(30));
    }

    [Theory]
    [InlineData("50", "49.9999")]
    [InlineData("33.33", "33.3299")]
    [InlineData("1", "0.9999")]
    public void An_exit_by_percent_rounds_down_to_4_decimals(string percent, string expected)
    {
        var t = Long();
        t.Buy(99.9999m, 100m);

        var fill = t.AddExitByPercent(Parse(percent), Price.Create(105m), 0m, T0.AddMinutes(1), Now);

        fill.Quantity.Should().Be(Parse(expected));
        t.Status.Should().Be(TradeStatus.Open);
    }

    [Fact]
    public void An_exit_by_percent_uses_the_position_open_at_its_time_and_needs_one()
    {
        var t = Long();
        t.Buy(100, 100m, 0);
        t.Buy(100, 100m, 60);

        t.AddExitByPercent(50m, Price.Create(101m), 0m, T0.AddMinutes(30), Now).Quantity.Should().Be(50m);

        var before = () => t.AddExitByPercent(50m, Price.Create(101m), 0m, T0.AddMinutes(-5), Now);
        before.Should().Throw<DomainException>().WithMessage("There's no open position to exit at that time.");
    }

    [Fact]
    public void Overselling_is_refused_with_the_held_quantity_and_nothing_changes()
    {
        var t = Long();
        t.Buy(100, 100m);
        var version = t.UpdatedAtUtc;

        var act = () => t.Sell(101, 110m, 5);

        var ex = act.Should().Throw<OversellException>().Which;
        ex.Held.Should().Be(100m);
        ex.Message.Should().Be("You can't sell more than you hold.");
        ex.MessageWithQuantity().Should().Be("You can't sell more than the 100 shares you hold.");
        t.Fills.Should().ContainSingle();
        t.Status.Should().Be(TradeStatus.Open);
        t.UpdatedAtUtc.Should().Be(version);
    }

    [Fact]
    public void A_sell_dated_before_the_first_buy_is_refused()
    {
        var t = Long();
        t.Buy(100, 100m, 10);

        var act = () => t.Sell(50, 101m, 0);

        act.Should().Throw<DomainException>().WithMessage("A long trade starts with a buy*");
        t.Fills.Should().ContainSingle();
    }

    [Fact]
    public void A_fill_after_the_position_closed_is_refused()
    {
        var t = Long();
        t.Buy(100, 100m, 0);
        t.Sell(100, 101m, 10);

        var buy = () => t.Buy(10, 99m, 20);
        var sell = () => t.Sell(10, 99m, 20);

        buy.Should().Throw<DomainException>().WithMessage("This trade is closed*");
        sell.Should().Throw<DomainException>();
        t.Status.Should().Be(TradeStatus.Closed);
    }

    [Fact]
    public void A_first_fill_on_the_exit_side_is_refused()
    {
        var act = () => Long().Sell(10, 100m);
        act.Should().Throw<DomainException>();
        var shortAct = () => Short().Buy(10, 50m);
        shortAct.Should().Throw<DomainException>().WithMessage("A short trade starts with a sell*");
    }

    [Fact]
    public void A_short_opens_with_a_sell_closes_with_a_buy_and_cant_overbuy()
    {
        var t = Short();
        t.Sell(100, 50m, 0);
        t.Status.Should().Be(TradeStatus.Open);

        var over = () => t.Buy(101, 45m, 5);
        over.Should().Throw<OversellException>().Which.MessageWithQuantity().Should().Be("You can't buy back more than the 100 shares you're short.");

        t.Buy(100, 45m, 10);
        t.Status.Should().Be(TradeStatus.Closed);
    }

    [Fact]
    public void A_fill_in_the_future_is_refused_but_5_minutes_is_tolerated()
    {
        var t = Long();
        var now = T0;
        var later = () => t.AddFill(FillSide.Buy, Quantity.Create(1), Price.Create(1), 0m, now.AddMinutes(6), now);
        later.Should().Throw<DomainException>().WithMessage("The fill time can't be in the future.");
        t.AddFill(FillSide.Buy, Quantity.Create(1), Price.Create(1), 0m, now.AddMinutes(5), now).Should().NotBeNull();
    }

    [Fact]
    public void Negative_fees_are_refused()
    {
        var act = () => Long().Buy(1, 1m, fees: -1m);
        act.Should().Throw<DomainException>().WithMessage("Fees can't be negative.");
    }

    [Fact]
    public void Deleting_the_last_exit_reopens_a_closed_trade()
    {
        var t = Long();
        t.Buy(100, 100m, 0);
        var exit = t.Sell(100, 110m, 10);
        t.Status.Should().Be(TradeStatus.Closed);

        t.RemoveFill(exit.Id, Now);

        t.Status.Should().Be(TradeStatus.Open);
        t.ClosedAtUtc.Should().BeNull();
        TradeCalculator.Calculate(t, null, Now).OpenQuantity.Should().Be(100m);
    }

    [Fact]
    public void Deleting_the_only_entry_while_an_exit_remains_is_refused()
    {
        var t = Long();
        var entry = t.Buy(100, 100m, 0);
        t.Sell(50, 110m, 10);

        var act = () => t.RemoveFill(entry.Id, Now);

        act.Should().Throw<DomainException>();
        t.Fills.Should().HaveCount(2);
    }

    [Fact]
    public void Deleting_every_fill_returns_the_trade_to_planned()
    {
        var t = Long();
        var entry = t.Buy(100, 100m, 0);
        t.RemoveFill(entry.Id, Now);
        t.Status.Should().Be(TradeStatus.Planned);
        t.OpenedAtUtc.Should().BeNull();
    }

    [Fact]
    public void An_edit_that_would_oversell_is_refused_and_the_fill_is_unchanged()
    {
        var t = Long();
        t.Buy(100, 100m, 0);
        var exit = t.Sell(50, 110m, 10);

        var act = () => t.EditFill(exit.Id, FillSide.Sell, Quantity.Create(150), Price.Create(110m), null, exit.ExecutedAtUtc, Now);

        act.Should().Throw<OversellException>();
        exit.Quantity.Should().Be(50m);
        t.Status.Should().Be(TradeStatus.Open);
    }

    [Fact]
    public void An_edit_with_null_quantity_and_fees_keeps_them()
    {
        var t = Long();
        var fill = t.Buy(100, 100m, 0, fees: 1.5m);

        var changed = t.EditFill(fill.Id, FillSide.Buy, null, Price.Create(101m), null, fill.ExecutedAtUtc, Now);

        changed.Should().BeTrue();
        fill.Quantity.Should().Be(100m);
        fill.Fees.Should().Be(1.5m);
        fill.Price.Should().Be(101m);
    }

    [Fact]
    public void An_edit_that_changes_nothing_reports_no_change()
    {
        var t = Long();
        var fill = t.Buy(100, 100m, 0);
        var updated = t.UpdatedAtUtc;

        t.EditFill(fill.Id, FillSide.Buy, Quantity.Create(100), Price.Create(100m), 0m, fill.ExecutedAtUtc, Now.AddDays(1)).Should().BeFalse();
        t.UpdatedAtUtc.Should().Be(updated);
    }

    [Fact]
    public void An_edit_can_close_and_reopen_a_trade()
    {
        var t = Long();
        t.Buy(100, 100m, 0);
        var exit = t.Sell(50, 110m, 10);

        t.EditFill(exit.Id, FillSide.Sell, Quantity.Create(100), Price.Create(110m), null, exit.ExecutedAtUtc, Now);
        t.Status.Should().Be(TradeStatus.Closed);

        t.EditFill(exit.Id, FillSide.Sell, Quantity.Create(40), Price.Create(110m), null, exit.ExecutedAtUtc, Now);
        t.Status.Should().Be(TradeStatus.Open);
    }

    [Fact]
    public void Editing_or_deleting_a_missing_fill_is_refused()
    {
        var t = Long();
        var edit = () => t.EditFill(Guid.NewGuid(), FillSide.Buy, null, Price.Create(1m), null, T0, Now);
        var remove = () => t.RemoveFill(Guid.NewGuid(), Now);
        edit.Should().Throw<DomainException>().WithMessage("This fill no longer exists.");
        remove.Should().Throw<DomainException>();
    }

    [Fact]
    public void Fills_with_the_same_time_are_replayed_in_creation_order()
    {
        var t = Long();
        t.Buy(100, 100m, 0);
        t.Sell(100, 101m, 0);
        t.Status.Should().Be(TradeStatus.Closed);
        t.Fills.Select(f => f.Sequence).Should().Equal(1, 2);
    }

    [Fact]
    public void Delete_and_restore()
    {
        var t = Long();
        t.Delete(Owner, Now);
        t.IsDeleted.Should().BeTrue();
        t.DeletedByUserId.Should().Be(Owner);

        var change = () => t.Buy(1, 1m);
        change.Should().Throw<DomainException>().WithMessage("A deleted trade can't be changed.");
        var again = () => t.Delete(Owner, Now);
        again.Should().Throw<DomainException>();

        t.Restore(Now);
        t.IsDeleted.Should().BeFalse();
        t.DeletedAtUtc.Should().BeNull();
        var restoreActive = () => t.Restore(Now);
        restoreActive.Should().Throw<DomainException>();
    }

    [Fact]
    public void Details_edit_trims_text_and_reports_changes()
    {
        var t = Long();
        t.EditDetails(null, Price.Create(100m), "  ", null, null, Now).Should().BeFalse();
        t.EditDetails(null, Price.Create(100m), " Flag ", " n ", Rating.Create(5), Now).Should().BeTrue();
        t.Setup.Should().Be("Flag");
        t.Notes.Should().Be("n");
        t.Rating.Should().Be(5);

        var tooLong = () => t.EditDetails(null, null, new string('x', 101), null, null, Now);
        tooLong.Should().Throw<DomainException>();
    }

    [Fact]
    public void Quantity_and_fees_are_money_fields_and_the_version_is_not_audited()
    {
        AuditAttributes.GetMoneyProperties(typeof(TradeFill)).Should().BeEquivalentTo(nameof(TradeFill.Quantity), nameof(TradeFill.Fees));
        AuditAttributes.GetMoneyProperties(typeof(Trade)).Should().BeEmpty();
        AuditAttributes.GetMoneyProperties(typeof(TradeStop)).Should().BeEmpty();
        AuditAttributes.GetMoneyProperties(typeof(TradeTarget)).Should().BeEmpty();
        AuditAttributes.GetAuditIgnoredProperties(typeof(Trade)).Should().BeEquivalentTo(nameof(Trade.Version));
        new[] { typeof(Trade), typeof(TradeFill), typeof(TradeStop), typeof(TradeTarget) }
            .Should().OnlyContain(type => typeof(IAuditable).IsAssignableFrom(type) && typeof(IOwnedByUser).IsAssignableFrom(type));
    }

    [Fact]
    public void Every_child_change_moves_updated_at()
    {
        var t = Long();
        var stamps = new List<DateTimeOffset>();
        var now = T0;

        DateTimeOffset Next() => now = now.AddMinutes(1);

        var fill = t.AddFill(FillSide.Buy, Quantity.Create(10), Price.Create(100m), 0m, T0, Next());
        stamps.Add(t.UpdatedAtUtc);
        t.EditFill(fill.Id, FillSide.Buy, null, Price.Create(99m), null, T0, Next());
        stamps.Add(t.UpdatedAtUtc);
        t.SetInitialStop(Price.Create(95m), Next());
        stamps.Add(t.UpdatedAtUtc);
        t.MoveStop(Price.Create(97m), Next());
        stamps.Add(t.UpdatedAtUtc);
        t.UndoLastStopMove(Next());
        stamps.Add(t.UpdatedAtUtc);
        t.SetTargets([Target(1, 110m, 50m)], 3, Next());
        stamps.Add(t.UpdatedAtUtc);
        t.RemoveFill(fill.Id, Next());
        stamps.Add(t.UpdatedAtUtc);

        stamps.Should().OnlyHaveUniqueItems().And.BeInAscendingOrder();
    }

    private static decimal Parse(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
