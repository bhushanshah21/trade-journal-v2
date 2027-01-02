using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Tests.Support;
using static TradeJournal.Infrastructure.Tests.Support.JournalSeed;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>
/// Added by QA for the UI fixes plan, criterion 12: the effective style in SQL with a fixed clock (including New York
/// midnight), and that reading trades through every query that shows a style writes no audit row and stores nothing.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class UiFixesQaTests(PostgresFixture fixture)
{
    /// <summary>2027-01-01 15:00 in New York.</summary>
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Criterion_12_the_style_filter_uses_the_effective_style_and_reading_writes_no_audit_row()
    {
        await using var host = await TestHost.CreateAsync(fixture, configure: s =>
        {
            s.TryAddSingleton<TimeProvider>(new FixedTimeProvider(Now));
            s.TryAddSingleton<IDateTimeProvider>(new FixedClock(Now));
        });
        var a = await host.CreateUserAsync("qa-style@example.com", roles: Roles.User);
        var main = await PortfolioAsync(host, a);

        // Opened 2026-12-28 10:00 New York, never styled: Swing (auto) on 2027-01-01.
        var overnight = await OpenAsync(host, a, main, "MSFT", new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.Zero));
        // 2027-01-01 04:30 UTC is 2026-12-31 23:30 New York: held past New York midnight, so Swing.
        var beforeMidnight = await OpenAsync(host, a, main, "AMD", new DateTimeOffset(2027, 1, 1, 4, 30, 0, TimeSpan.Zero));
        // 2027-01-01 05:30 UTC is 00:30 New York today: still Day.
        var afterMidnight = await OpenAsync(host, a, main, "INTC", new DateTimeOffset(2027, 1, 1, 5, 30, 0, TimeSpan.Zero));
        // Opened today at 09:30 New York: Day (auto).
        var today = await OpenAsync(host, a, main, "AAPL", new DateTimeOffset(2027, 1, 1, 14, 30, 0, TimeSpan.Zero));
        // Opened 2026-12-28, style set by hand to Day: stays Day.
        var byHand = await OpenAsync(host, a, main, "TSLA", new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.Zero), TradeStyle.Day);
        // Opened and closed on 2026-12-28: a closed day trade keeps its stored Day.
        var closedDay = await OpenAsync(host, a, main, "NVDA", new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.Zero));
        await SendAsync(host, a, new AddFillCommand(closedDay, FillSide.Sell, 10m, null, 110m, 0m, new DateTimeOffset(2026, 12, 28, 17, 0, 0, TimeSpan.Zero), await VersionAsync(host, a, closedDay)));
        var planned = await PlannedAsync(host, a, main, "META");

        var auditBefore = (await host.AuditRowsAsync()).Count;
        var storedBefore = await StoredAsync(host);

        var swing = (await SendAsync(host, a, new ListMyTradesQuery(new JournalFilter(Style: TradeStyle.Swing), 0, 100))).Items;
        var day = (await SendAsync(host, a, new ListMyTradesQuery(new JournalFilter(Style: TradeStyle.Day), 0, 100))).Items;
        var all = (await SendAsync(host, a, new ListMyTradesQuery(new JournalFilter(), 0, 100))).Items;
        var detail = await SendAsync(host, a, new GetMyTradeQuery(overnight));
        var todayDetail = await SendAsync(host, a, new GetMyTradeQuery(today));
        await SendAsync(host, a, new ListMyJournalQuery(new JournalFilter(Style: TradeStyle.Swing)));
        await SendAsync(host, a, new GetMyJournalStatsQuery(new JournalFilter(Style: TradeStyle.Day), "America/New_York"));

        swing.Select(t => t.Id).Should().BeEquivalentTo([overnight, beforeMidnight]);
        day.Select(t => t.Id).Should().BeEquivalentTo([afterMidnight, today, byHand, closedDay, planned]);
        swing.Should().OnlyContain(t => t.Style == TradeStyle.Swing, "the filter matches what the list shows");
        day.Should().OnlyContain(t => t.Style == TradeStyle.Day);
        all.Single(t => t.Id == byHand).Style.Should().Be(TradeStyle.Day);
        detail.Style.Should().Be(TradeStyle.Swing);
        detail.StyleSetByUser.Should().BeFalse("so the page shows Swing (auto)");
        todayDetail.Style.Should().Be(TradeStyle.Day);
        todayDetail.StyleSetByUser.Should().BeFalse("so the page shows Day (auto)");

        (await host.AuditRowsAsync()).Count.Should().Be(auditBefore, "reading trades never writes an audit row");
        (await StoredAsync(host)).Should().BeEquivalentTo(storedBefore, "the effective style is worked out on read and never stored");
        storedBefore.Single(s => s.Id == overnight).Style.Should().Be(TradeStyle.Day);
    }

    private static async Task<List<(Guid Id, TradeStyle Style, bool SetByUser, uint Version)>> StoredAsync(TestHost host)
    {
        await using var raw = host.RawContext();
        var rows = await raw.Trades.AsNoTracking().Select(t => new { t.Id, t.Style, t.StyleSetByUser, t.Version }).ToListAsync();
        return rows.Select(r => (r.Id, r.Style, r.StyleSetByUser, r.Version)).OrderBy(r => r.Id).ToList();
    }

    private static Task<Guid> OpenAsync(TestHost host, AppUser user, Guid portfolioId, string symbol, DateTimeOffset at, TradeStyle? style = null) =>
        SendAsync(host, user, new CreateTradeCommand(portfolioId, symbol, TradeDirection.Long, style, 100m, 95m, [], null, null, null, new FirstFillInput(10m, 100m, 0m, at)));

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
