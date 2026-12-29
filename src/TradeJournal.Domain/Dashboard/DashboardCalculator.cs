using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Dashboard;

/// <summary>
/// The dashboard's figures over the trades and portfolios in scope. Pure, no I/O. Period figures come from
/// <see cref="JournalStatsCalculator"/> over the trades closed in the range, so they match the stats page. Deleted trades and
/// trades of portfolios outside the scope don't count.
/// </summary>
public static class DashboardCalculator
{
    public const int MaxOpenPositions = 50;
    public const int MaxAttentionItems = 10;
    public const int MaxRecentlyClosed = 5;
    public const int MaxTopSetups = 3;

    /// <summary>An open option is "expiring soon" from this many days before its expiration, up to the day itself.</summary>
    public const int ExpiringSoonDays = 7;

    public static Dashboard Calculate(
        IReadOnlyList<JournalStatsTrade> trades,
        IReadOnlyList<DashboardPortfolio> portfolios,
        IReadOnlyCollection<TradeLabel> labels,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        DateTimeOffset nowUtc,
        TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(trades);
        ArgumentNullException.ThrowIfNull(portfolios);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(timeZone);

        var inScope = portfolios.Select(p => p.Id).ToHashSet();
        var live = trades.Where(t => !t.Trade.IsDeleted && inScope.Contains(t.PortfolioId)).ToList();
        var closed = live
            .Where(t => t.Trade.Status == TradeStatus.Closed)
            .OrderBy(ClosedAt)
            .ThenBy(t => t.Trade.Id)
            .ToList();
        var inPeriod = closed.Where(t => (fromUtc is null || ClosedAt(t) >= fromUtc) && (toUtc is null || ClosedAt(t) <= toUtc)).ToList();
        var today = TradeStyleRule.MarketDate(nowUtc);
        var open = live
            .Where(t => t.Trade.Status == TradeStatus.Open)
            .OrderBy(t => t.Trade.OpenedAtUtc ?? t.Trade.CreatedAtUtc)
            .ThenBy(t => t.Trade.Id)
            .Select(t => new OpenPositionRow(
                t,
                OpenPositionCalculator.Calculate(t.Trade, t.Metrics, t.StartingBalance),
                DaysLeft(t.Trade, today),
                t.Trade.IsPastExpiration(nowUtc)))
            .ToList();

        var period = JournalStatsCalculator.Calculate(inPeriod, labels, timeZone);

        return new Dashboard(
            period,
            Summaries(portfolios, live, period, open),
            Totals(portfolios, period, open),
            open.Take(MaxOpenPositions).ToList(),
            open.Count,
            Attention(open, inPeriod, today),
            closed.AsEnumerable().Reverse().Take(MaxRecentlyClosed).ToList(),
            TopSetups(period),
            Streak(closed));
    }

    /// <summary>
    /// The period figures come from the stats' portfolio breakdown, which already has them per portfolio, so the stats aren't
    /// worked out again for each one. A portfolio without closed trades in the period has no row there.
    /// </summary>
    private static List<PortfolioSummary> Summaries(
        IReadOnlyList<DashboardPortfolio> portfolios, List<JournalStatsTrade> live, JournalStats period, List<OpenPositionRow> open)
    {
        var liveBy = live.ToLookup(t => t.PortfolioId);
        var periodBy = period.Breakdowns[JournalBreakdownKind.Portfolio].ToDictionary(r => r.Key, StringComparer.Ordinal);
        var openBy = open.ToLookup(o => o.Source.PortfolioId);

        return portfolios
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Id)
            .Select(p =>
            {
                var results = periodBy.GetValueOrDefault(p.Id.ToString());
                var positions = openBy[p.Id].Select(o => o.Position).ToList();
                var allTime = liveBy[p.Id].Sum(t => t.Metrics.NetPnl);
                var periodNet = results?.NetPnl.Sum(a => a.Amount) ?? 0m;
                var risk = positions.Sum(o => o.OpenRisk ?? 0m);
                return new PortfolioSummary(
                    p,
                    Balance: p.StartingBalance + allTime,
                    AllTimeNetPnl: allTime,
                    AllTimeReturnPercent: OpenPositionCalculator.PercentOf(allTime, p.StartingBalance),
                    PeriodNetPnl: periodNet,
                    PeriodReturnPercent: OpenPositionCalculator.PercentOf(periodNet, p.StartingBalance),
                    PeriodTrades: results?.Trades ?? 0,
                    PeriodWinRate: results?.WinRate,
                    PeriodTotalR: results?.TotalR,
                    OpenTrades: positions.Count,
                    OpenTradesWithoutStop: positions.Count(o => !o.HasStop),
                    ExposurePercent: OpenPositionCalculator.PercentOf(positions.Sum(o => o.Exposure), p.StartingBalance),
                    OpenRisk: risk,
                    OpenRiskPercent: OpenPositionCalculator.PercentOf(risk, p.StartingBalance),
                    HasTrades: liveBy[p.Id].Any());
            })
            .ToList();
    }

    private static DashboardTotals Totals(IReadOnlyList<DashboardPortfolio> portfolios, JournalStats period, List<OpenPositionRow> open)
    {
        var netPnl = period.Currencies.ToDictionary(c => c.CurrencyCode, c => c.NetPnl, StringComparer.Ordinal);
        return new DashboardTotals(
            period.Trades,
            period.WinRate,
            period.TotalR,
            portfolios
                .Select(p => p.CurrencyCode)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .Select(code => new CurrencyAmount(code, netPnl.GetValueOrDefault(code)))
                .ToList(),
            open.Count,
            open.Count(o => !o.Position.HasStop));
    }

    private static List<AttentionGroup> Attention(List<OpenPositionRow> open, List<JournalStatsTrade> inPeriod, DateOnly today)
    {
        // An array: a list built from a collection expression makes the assembly reference more than the base library.
        AttentionGroup[] groups =
        [
            Group(AttentionKind.NoStop, open.Where(o => !o.Position.HasStop).Select(Item)),
            Group(AttentionKind.PastExpiration, open.Where(o => o.PastExpiration).Select(Item)),
            Group(AttentionKind.ExpiringSoon, open.Where(o => o.DaysLeft is >= 0 and <= ExpiringSoonDays).Select(Item)),
            Group(
                AttentionKind.NotReviewed,
                inPeriod
                    .Where(t => t.Trade.Rating is null && string.IsNullOrWhiteSpace(t.Trade.Notes))
                    .Reverse()
                    .Select(t => new AttentionItem(t, DaysLeft(t.Trade, today)))),
        ];
        return groups.Where(g => g.TotalCount > 0).ToList();

        static AttentionItem Item(OpenPositionRow row) => new(row.Source, row.DaysLeft);

        static AttentionGroup Group(AttentionKind kind, IEnumerable<AttentionItem> matching)
        {
            var all = matching.ToList();
            return new AttentionGroup(kind, all.Count, all.Take(MaxAttentionItems).ToList());
        }
    }

    /// <summary>The setups with the highest total R. Trades without a setup (the empty key) and setups without any R are left out.</summary>
    private static List<BreakdownRow> TopSetups(JournalStats period) =>
        period.Breakdowns[JournalBreakdownKind.Setup]
            .Where(r => r.Key.Length > 0 && r.TotalR is not null)
            .OrderByDescending(r => r.TotalR)
            .ThenByDescending(r => r.Trades)
            .ThenBy(r => r.Label, StringComparer.OrdinalIgnoreCase)
            .Take(MaxTopSetups)
            .ToList();

    private static CurrentStreak Streak(List<JournalStatsTrade> closed)
    {
        if (closed.Count == 0)
        {
            return CurrentStreak.None;
        }

        var last = TradeOutcomes.Of(closed[^1].Metrics);
        return last == TradeOutcome.Breakeven
            ? CurrentStreak.None
            : new CurrentStreak(last, closed.AsEnumerable().Reverse().TakeWhile(t => TradeOutcomes.Of(t.Metrics) == last).Count());
    }

    /// <summary>
    /// Counted from today's New York date. <see cref="TradeMetrics.DaysToExpiration"/> counts from the day the trade was
    /// opened, so it can't tell what expires soon.
    /// </summary>
    private static int? DaysLeft(Trade trade, DateOnly today) =>
        trade.ExpirationDate is { } expiration ? expiration.DayNumber - today.DayNumber : null;

    private static DateTimeOffset ClosedAt(JournalStatsTrade t) => t.Trade.ClosedAtUtc ?? t.Trade.UpdatedAtUtc;
}
