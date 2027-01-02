using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Tests;

/// <summary>UI fixes criterion 12: the style shown for a trade the user never styled reflects its holding so far.</summary>
public sealed class TradeStyleEffectiveTests
{
    // 2026-12-28 15:00 UTC is 10:00 in New York.
    private static readonly DateTimeOffset OpenedMonday = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    // 2027-01-01 20:00 UTC is 15:00 in New York on Friday.
    private static readonly DateTimeOffset Friday = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_open_trade_held_overnight_shows_swing() =>
        TradeStyleRule.Effective(TradeStyle.Day, setByUser: false, OpenedMonday, closedAtUtc: null, Friday).Should().Be(TradeStyle.Swing);

    [Fact]
    public void An_open_trade_opened_today_in_new_york_shows_day()
    {
        // 2027-01-01 04:30 UTC is still 2026-12-31 in New York, the same market date as the open.
        var opened = new DateTimeOffset(2026, 12, 31, 15, 0, 0, TimeSpan.Zero);
        TradeStyleRule.Effective(TradeStyle.Day, false, opened, null, new DateTimeOffset(2027, 1, 1, 4, 30, 0, TimeSpan.Zero)).Should().Be(TradeStyle.Day);
    }

    [Fact]
    public void A_style_set_by_hand_is_shown_as_set() =>
        TradeStyleRule.Effective(TradeStyle.Day, setByUser: true, OpenedMonday, null, Friday).Should().Be(TradeStyle.Day);

    [Fact]
    public void A_closed_trade_shows_its_stored_style() =>
        TradeStyleRule.Effective(TradeStyle.Day, false, OpenedMonday, OpenedMonday.AddHours(2), Friday).Should().Be(TradeStyle.Day);

    [Fact]
    public void A_planned_trade_shows_its_stored_style() =>
        TradeStyleRule.Effective(TradeStyle.Day, false, openedAtUtc: null, closedAtUtc: null, Friday).Should().Be(TradeStyle.Day);

    [Fact]
    public void The_start_of_the_market_day_is_midnight_in_new_york() =>
        TradeStyleRule.StartOfMarketDayUtc(Friday).Should().Be(new DateTimeOffset(2027, 1, 1, 5, 0, 0, TimeSpan.Zero));

    [Fact]
    public void The_trade_reports_its_effective_style_without_changing_what_is_stored()
    {
        var t = TradeBuilder.Long();
        t.AddFill(FillSide.Buy, Quantity.Create(10), Price.Create(100m), 0m, OpenedMonday, OpenedMonday);

        t.EffectiveStyle(Friday).Should().Be(TradeStyle.Swing);
        t.Style.Should().Be(TradeStyle.Day);
        t.StyleSetByUser.Should().BeFalse();
    }
}
