using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>Plan task 3: the automatic Day or Swing label on New York dates (acceptance criterion 13).</summary>
public sealed class TradeStyleRuleTests
{
    // 2026-12-07 is in winter time: New York is UTC-5.
    private static readonly DateTimeOffset Ny10Am = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Opened_and_closed_on_the_same_new_york_date_is_day()
    {
        var t = Long();
        t.AddFill(FillSide.Buy, Quantity.Create(10), Price.Create(100m), 0m, Ny10Am, Now);
        t.AddFill(FillSide.Sell, Quantity.Create(10), Price.Create(101m), 0m, Ny10Am.AddHours(5), Now);

        t.Style.Should().Be(TradeStyle.Day);
    }

    [Fact]
    public void Closed_on_the_next_new_york_date_becomes_swing_and_reopening_returns_it_to_day()
    {
        var t = Long();
        t.AddFill(FillSide.Buy, Quantity.Create(10), Price.Create(100m), 0m, Ny10Am, Now);
        var exit = t.AddFill(FillSide.Sell, Quantity.Create(10), Price.Create(101m), 0m, Ny10Am.AddDays(1), Now);
        t.Style.Should().Be(TradeStyle.Swing);
        t.StyleSetByUser.Should().BeFalse();

        t.RemoveFill(exit.Id, Now);
        t.Style.Should().Be(TradeStyle.Day);
    }

    [Fact]
    public void A_style_set_by_hand_is_never_changed()
    {
        var t = Long(style: TradeStyle.Day);
        t.StyleSetByUser.Should().BeTrue();
        t.AddFill(FillSide.Buy, Quantity.Create(10), Price.Create(100m), 0m, Ny10Am, Now);
        t.AddFill(FillSide.Sell, Quantity.Create(10), Price.Create(101m), 0m, Ny10Am.AddDays(2), Now);

        t.Style.Should().Be(TradeStyle.Day);
    }

    [Fact]
    public void Setting_the_style_in_the_details_marks_it_as_set_by_hand()
    {
        var t = Long();
        t.EditDetails(TradeStyle.Day, Price.Create(100m), null, null, null, Now).Should().BeTrue();
        t.StyleSetByUser.Should().BeTrue();
        t.AddFill(FillSide.Buy, Quantity.Create(10), Price.Create(100m), 0m, Ny10Am, Now);
        t.AddFill(FillSide.Sell, Quantity.Create(10), Price.Create(101m), 0m, Ny10Am.AddDays(1), Now);
        t.Style.Should().Be(TradeStyle.Day);
    }

    [Fact]
    public void Utc_midnight_is_not_a_new_york_date_change()
    {
        // 23:30 UTC is 18:30 in New York; 03:00 UTC the next UTC day is still 22:00 the same New York day.
        var open = new DateTimeOffset(2026, 12, 7, 23, 30, 0, TimeSpan.Zero);
        var close = new DateTimeOffset(2026, 12, 8, 3, 0, 0, TimeSpan.Zero);
        TradeStyleRule.Automatic(open, close).Should().Be(TradeStyle.Day);

        // 05:00 UTC on Dec 8 is midnight in New York: a new date.
        TradeStyleRule.Automatic(open, new DateTimeOffset(2026, 12, 8, 5, 0, 0, TimeSpan.Zero)).Should().Be(TradeStyle.Swing);
    }

    [Fact]
    public void New_york_midnight_follows_daylight_saving_time()
    {
        // 2026-03-08: clocks spring forward. After that New York is UTC-4, so 03:59 UTC on Mar 9 is still Mar 8.
        var open = new DateTimeOffset(2026, 3, 8, 14, 0, 0, TimeSpan.Zero);
        TradeStyleRule.Automatic(open, new DateTimeOffset(2026, 3, 9, 3, 59, 0, TimeSpan.Zero)).Should().Be(TradeStyle.Day);
        TradeStyleRule.Automatic(open, new DateTimeOffset(2026, 3, 9, 4, 0, 0, TimeSpan.Zero)).Should().Be(TradeStyle.Swing);

        // 2026-11-01: clocks fall back. On Nov 1 New York is UTC-5 from 06:00 UTC, so 04:30 UTC on Nov 2 is still Nov 1.
        var autumn = new DateTimeOffset(2026, 11, 1, 15, 0, 0, TimeSpan.Zero);
        TradeStyleRule.Automatic(autumn, new DateTimeOffset(2026, 11, 2, 4, 30, 0, TimeSpan.Zero)).Should().Be(TradeStyle.Day);
        TradeStyleRule.Automatic(autumn, new DateTimeOffset(2026, 11, 2, 5, 0, 0, TimeSpan.Zero)).Should().Be(TradeStyle.Swing);
    }

    [Fact]
    public void An_open_or_planned_trade_is_day() =>
        TradeStyleRule.Automatic(Ny10Am, null).Should().Be(TradeStyle.Day);
}
