using System.Globalization;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Journal;

/// <summary>
/// The stats page's figures over a filtered set of trades. Pure, no I/O. Only closed, not deleted trades count; open and
/// planned trades are counted as left out. Outcomes go by the sign of net P&amp;L. R figures use trades with an initial
/// stop only. Money is grouped by currency and never added across currencies; counts, win rate, %, R and the R curve
/// combine every trade. Month and weekday breakdowns use <c>timeZone</c>. Nothing divides by zero.
/// </summary>
public static class JournalStatsCalculator
{
    public const string NoSetupLabel = "No setup";
    public const string NoRatingLabel = "No rating";

    /// <summary>Lower edges of the R buckets after the first: below -2, -2 to -1, ..., 3 or more.</summary>
    private static readonly decimal[] BucketEdges = [-2m, -1m, 0m, 1m, 2m, 3m];

    public static JournalStats Calculate(
        IReadOnlyList<JournalStatsTrade> trades, IReadOnlyCollection<TradeLabel> labels, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(trades);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(timeZone);

        var live = trades.Where(t => !t.Trade.IsDeleted).ToList();
        var closed = live
            .Where(t => t.Trade.Status == TradeStatus.Closed)
            .Select(t => new Row(t, TradeOutcomes.Of(t.Metrics)))
            .OrderBy(r => r.ClosedAtUtc)
            .ThenBy(r => r.Source.Trade.Id)
            .ToList();

        var wins = closed.Where(r => r.Outcome == TradeOutcome.Win).ToList();
        var losses = closed.Where(r => r.Outcome == TradeOutcome.Loss).ToList();
        var withR = closed.Where(r => r.R is not null).ToList();
        var rValues = withR.Select(r => r.R!.Value).ToList();

        var currencies = closed
            .GroupBy(r => r.Source.CurrencyCode, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => Currency(g.Key, g.ToList()))
            .ToList();

        var portfolios = closed.Select(r => r.Source.PortfolioId).Distinct().ToList();
        var (winStreak, lossStreak) = Streaks(closed);
        var rCurve = Curve(withR, r => r.R!.Value);

        var stats = new JournalStats(
            Trades: closed.Count,
            Wins: wins.Count,
            Losses: losses.Count,
            Breakevens: closed.Count - wins.Count - losses.Count,
            WinRate: Percent(wins.Count, closed.Count),
            OpenTradesLeftOut: live.Count(t => t.Trade.Status == TradeStatus.Open),
            PlannedTradesLeftOut: live.Count(t => t.Trade.Status == TradeStatus.Planned),
            TradesWithoutStop: closed.Count - withR.Count,
            TradesWithR: withR.Count,
            Currencies: currencies,
            ProfitFactor: currencies.Count == 1 ? currencies[0].ProfitFactor : null,
            AverageWinPercent: Average(wins.Select(r => r.Source.Metrics.PnlPercent)),
            AverageLossPercent: Average(losses.Select(r => r.Source.Metrics.PnlPercent)),
            LargestWinPercent: Max(wins.Select(r => r.Source.Metrics.PnlPercent)),
            LargestLossPercent: Min(losses.Select(r => r.Source.Metrics.PnlPercent)),
            AveragePnlPercent: Average(closed.Select(r => r.Source.Metrics.PnlPercent)),
            LargestWinR: Max(wins.Select(r => r.R)),
            LargestLossR: Min(losses.Select(r => r.R)),
            AverageR: rValues.Count == 0 ? null : rValues.Average(),
            MedianR: Median(rValues),
            ExpectancyR: rValues.Count == 0 ? null : rValues.Average(),
            TotalR: rValues.Count == 0 ? null : rValues.Sum(),
            MaxDrawdownR: rValues.Count == 0 ? null : MaxDrawdown(rCurve),
            AccountPercent: portfolios.Count == 1 ? Sum(closed.Select(r => r.Source.Metrics.AccountPercent)) : null,
            AverageHoldingWinners: AverageTime(wins.Select(r => r.Source.Metrics.HoldingTime)),
            AverageHoldingLosers: AverageTime(losses.Select(r => r.Source.Metrics.HoldingTime)),
            LongestWinStreak: winStreak,
            LongestLossStreak: lossStreak,
            RDistribution: Buckets(rValues),
            RCurve: rCurve,
            Breakdowns: Breakdowns(closed, labels, timeZone));

        // Largest win and loss by R and by % can be different trades, so each figure names its own trade.
        return stats with
        {
            LargestWinRTrade = wins.Where(r => r.R is not null).MaxBy(r => r.R)?.Source.Trade.DisplayName,
            LargestLossRTrade = losses.Where(r => r.R is not null).MinBy(r => r.R)?.Source.Trade.DisplayName,
            LargestWinPercentTrade = wins.Where(r => r.Source.Metrics.PnlPercent is not null).MaxBy(r => r.Source.Metrics.PnlPercent)?.Source.Trade.DisplayName,
            LargestLossPercentTrade = losses.Where(r => r.Source.Metrics.PnlPercent is not null).MinBy(r => r.Source.Metrics.PnlPercent)?.Source.Trade.DisplayName,
        };
    }

    /// <summary>The bucket an R value falls in, from 0 (below -2) to 6 (3 or more); a bucket includes its lower edge.</summary>
    public static int BucketIndex(decimal r)
    {
        var index = 0;
        while (index < BucketEdges.Length && r >= BucketEdges[index])
        {
            index++;
        }

        return index;
    }

    private static CurrencyStats Currency(string code, List<Row> rows)
    {
        var winPnl = rows.Where(r => r.Outcome == TradeOutcome.Win).Select(r => r.Source.Metrics.NetPnl).ToList();
        var lossPnl = rows.Where(r => r.Outcome == TradeOutcome.Loss).Select(r => r.Source.Metrics.NetPnl).ToList();
        var lossSum = lossPnl.Sum();
        return new CurrencyStats(
            code,
            rows.Count,
            winPnl.Count,
            lossPnl.Count,
            rows.Sum(r => r.Source.Metrics.NetPnl),
            rows.Sum(r => r.Source.Metrics.TotalFees),
            winPnl.Count == 0 ? null : winPnl.Average(),
            lossPnl.Count == 0 ? null : lossPnl.Average(),
            winPnl.Count == 0 ? null : winPnl.Max(),
            lossPnl.Count == 0 ? null : lossPnl.Min(),
            lossSum == 0m ? null : winPnl.Sum() / Math.Abs(lossSum),
            Curve(rows, r => r.Source.Metrics.NetPnl));
    }

    private static List<EquityPoint> Curve(IEnumerable<Row> ordered, Func<Row, decimal> value)
    {
        var total = 0m;
        var points = new List<EquityPoint>();
        foreach (var row in ordered)
        {
            total += value(row);
            points.Add(new EquityPoint(row.ClosedAtUtc, total));
        }

        return points;
    }

    /// <summary>The largest fall of the cumulative curve from a peak; the curve starts at 0.</summary>
    private static decimal MaxDrawdown(IEnumerable<EquityPoint> curve)
    {
        decimal peak = 0m, drawdown = 0m;
        foreach (var point in curve)
        {
            peak = Math.Max(peak, point.Value);
            drawdown = Math.Max(drawdown, peak - point.Value);
        }

        return drawdown;
    }

    /// <summary>Longest runs of wins and of losses in close order; a breakeven ends both.</summary>
    private static (int Wins, int Losses) Streaks(IEnumerable<Row> ordered)
    {
        int win = 0, loss = 0, bestWin = 0, bestLoss = 0;
        foreach (var row in ordered)
        {
            win = row.Outcome == TradeOutcome.Win ? win + 1 : 0;
            loss = row.Outcome == TradeOutcome.Loss ? loss + 1 : 0;
            bestWin = Math.Max(bestWin, win);
            bestLoss = Math.Max(bestLoss, loss);
        }

        return (bestWin, bestLoss);
    }

    private static List<RBucket> Buckets(IReadOnlyList<decimal> rValues)
    {
        var counts = new int[BucketEdges.Length + 1];
        foreach (var r in rValues)
        {
            counts[BucketIndex(r)]++;
        }

        var buckets = new List<RBucket>();
        for (var i = 0; i < counts.Length; i++)
        {
            decimal? from = i == 0 ? null : BucketEdges[i - 1];
            decimal? to = i == BucketEdges.Length ? null : BucketEdges[i];
            var label = (from, to) switch
            {
                (null, { } t) => $"Below {Number(t)}",
                ({ } f, null) => $"{Number(f)} or more",
                _ => $"{Number(from!.Value)} to {Number(to!.Value)}",
            };
            buckets.Add(new RBucket(label, from, to, counts[i]));
        }

        return buckets;
    }

    private static Dictionary<JournalBreakdownKind, IReadOnlyList<BreakdownRow>> Breakdowns(
        List<Row> closed, IReadOnlyCollection<TradeLabel> labels, TimeZoneInfo timeZone)
    {
        var byId = labels.GroupBy(l => l.Id).ToDictionary(g => g.Key, g => g.First());

        IReadOnlyList<BreakdownRow> Labels(LabelKind kind) => Group(
            closed.SelectMany(r => r.Source.Trade.LabelIds
                .Where(id => byId.TryGetValue(id, out var l) && l.Kind == kind)
                .Select(id => (Key: id.ToString(), Label: byId[id].Name, Order: (object)byId[id].Name.ToUpperInvariant(), Row: r))),
            byCount: true);

        return new Dictionary<JournalBreakdownKind, IReadOnlyList<BreakdownRow>>
        {
            [JournalBreakdownKind.Setup] = Group(
                closed.Select(r => r.Source.Trade.Setup is { } setup
                    ? (Key: SetupKey(setup), Label: setup.Trim(), Order: (object)SetupKey(setup), Row: r)
                    : (Key: string.Empty, Label: NoSetupLabel, Order: (object)"\uffff", Row: r)),
                byCount: true),
            [JournalBreakdownKind.Tag] = Labels(LabelKind.Tag),
            [JournalBreakdownKind.Mistake] = Labels(LabelKind.Mistake),
            [JournalBreakdownKind.Portfolio] = Group(
                closed.Select(r => (Key: r.Source.PortfolioId.ToString(), Label: r.Source.PortfolioName, Order: (object)r.Source.PortfolioName.ToUpperInvariant(), Row: r)),
                byCount: false,
                accountPercent: true),
            [JournalBreakdownKind.Instrument] = Group(
                closed.Select(r => (Key: r.Source.Trade.Instrument.ToString(), Label: r.Source.Trade.Instrument.ToString(), Order: (object)(int)r.Source.Trade.Instrument, Row: r)),
                byCount: false),
            [JournalBreakdownKind.Direction] = Group(
                closed.Select(r => (Key: r.Source.Trade.Direction.ToString(), Label: r.Source.Trade.Direction.ToString(), Order: (object)(int)r.Source.Trade.Direction, Row: r)),
                byCount: false),
            [JournalBreakdownKind.Style] = Group(
                closed.Select(r => (Key: r.Source.Trade.Style.ToString(), Label: r.Source.Trade.Style.ToString(), Order: (object)(int)r.Source.Trade.Style, Row: r)),
                byCount: false),
            [JournalBreakdownKind.Rating] = Group(
                closed.Select(r => r.Source.Trade.Rating is { } rating
                    ? (Key: rating.ToString(CultureInfo.InvariantCulture), Label: rating.ToString(CultureInfo.InvariantCulture), Order: (object)rating, Row: r)
                    : (Key: string.Empty, Label: NoRatingLabel, Order: (object)int.MaxValue, Row: r)),
                byCount: false),
            [JournalBreakdownKind.Month] = Group(
                closed.Select(r =>
                {
                    var local = TimeZoneInfo.ConvertTime(r.ClosedAtUtc, timeZone);
                    var key = local.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                    return (Key: key, Label: local.ToString("MMM yyyy", CultureInfo.InvariantCulture), Order: (object)key, Row: r);
                }),
                byCount: false),
            [JournalBreakdownKind.Weekday] = Group(
                closed.Select(r =>
                {
                    var day = TimeZoneInfo.ConvertTime(r.ClosedAtUtc, timeZone).DayOfWeek;
                    return (Key: day.ToString(), Label: day.ToString(), Order: (object)(((int)day + 6) % 7), Row: r);
                }),
                byCount: false),
        };
    }

    /// <summary>Setups group by their trimmed text ignoring case.</summary>
    public static string SetupKey(string setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        return setup.Trim().ToUpperInvariant();
    }

    private static List<BreakdownRow> Group(
        IEnumerable<(string Key, string Label, object Order, Row Row)> items, bool byCount, bool accountPercent = false)
    {
        var rows = items
            .GroupBy(i => i.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var members = g.Select(i => i.Row).ToList();
                var wins = members.Count(r => r.Outcome == TradeOutcome.Win);
                var rs = members.Where(r => r.R is not null).Select(r => r.R!.Value).ToList();
                var pnl = members
                    .GroupBy(r => r.Source.CurrencyCode, StringComparer.Ordinal)
                    .OrderBy(c => c.Key, StringComparer.Ordinal)
                    .Select(c => new CurrencyAmount(c.Key, c.Sum(r => r.Source.Metrics.NetPnl)))
                    .ToList();
                var row = new BreakdownRow(
                    g.Key,
                    g.First().Label,
                    members.Count,
                    wins,
                    Percent(wins, members.Count) ?? 0m,
                    rs.Count == 0 ? null : rs.Average(),
                    rs.Count == 0 ? null : rs.Sum(),
                    pnl,
                    accountPercent ? Sum(members.Select(r => r.Source.Metrics.AccountPercent)) : null);
                return (Row: row, g.First().Order);
            });

        var ordered = byCount
            ? rows.OrderByDescending(x => x.Row.Trades).ThenBy(x => x.Order, Comparer<object>.Default)
            : rows.OrderBy(x => x.Order, Comparer<object>.Default);
        return ordered.Select(x => x.Row).ToList();
    }

    private static decimal? Percent(int part, int whole) => whole == 0 ? null : (decimal)part / whole * 100m;

    private static decimal? Average(IEnumerable<decimal?> values)
    {
        var list = values.Where(v => v is not null).Select(v => v!.Value).ToList();
        return list.Count == 0 ? null : list.Average();
    }

    private static decimal? Sum(IEnumerable<decimal?> values)
    {
        var list = values.Where(v => v is not null).Select(v => v!.Value).ToList();
        return list.Count == 0 ? null : list.Sum();
    }

    private static decimal? Max(IEnumerable<decimal?> values) => values.Where(v => v is not null).Max();

    private static decimal? Min(IEnumerable<decimal?> values) => values.Where(v => v is not null).Min();

    private static decimal? Median(IReadOnlyList<decimal> values)
    {
        if (values.Count == 0)
        {
            return null;
        }

        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2m;
    }

    private static TimeSpan? AverageTime(IEnumerable<TimeSpan?> values)
    {
        var list = values.Where(v => v is not null).Select(v => v!.Value.Ticks).ToList();
        return list.Count == 0 ? null : TimeSpan.FromTicks((long)list.Average());
    }

    private static string Number(decimal value) =>
        value < 0 ? "\u2212" + (-value).ToString("0.##", CultureInfo.InvariantCulture) : value.ToString("0.##", CultureInfo.InvariantCulture);

    private sealed record Row(JournalStatsTrade Source, TradeOutcome Outcome)
    {
        public DateTimeOffset ClosedAtUtc => Source.Trade.ClosedAtUtc ?? Source.Trade.UpdatedAtUtc;

        public decimal? R => Source.Metrics.RMultiple;
    }
}
