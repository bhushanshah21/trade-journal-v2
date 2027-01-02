using TradeJournal.Domain.Journal;

namespace TradeJournal.Application.Journal;

/// <summary>
/// The money figures of the closed trades in one currency. Every money field is null, and <see cref="Curve"/> empty, while
/// the owner hides dollar amounts; counts and <see cref="ProfitFactor"/> (a ratio) still show.
/// </summary>
public sealed record CurrencyTotalsDto(
    string CurrencyCode,
    int Trades,
    int Wins,
    int Losses,
    decimal? NetPnl,
    decimal? Fees,
    decimal? AverageWin,
    decimal? AverageLoss,
    decimal? LargestWin,
    decimal? LargestLoss,
    decimal? ProfitFactor,
    IReadOnlyList<EquityPoint> Curve);

/// <summary>
/// A breakdown row. <see cref="NetPnl"/> holds one amount per currency, and is empty while the owner hides dollar amounts.
/// </summary>
public sealed record BreakdownRowDto(
    string Key,
    string Label,
    int Trades,
    int Wins,
    decimal WinRate,
    decimal? AverageR,
    decimal? TotalR,
    IReadOnlyList<CurrencyAmount> NetPnl,
    decimal? AccountPercent);

/// <summary>
/// The stats page's figures for the filtered closed trades. Built only by <see cref="JournalStatsMapper"/>. While
/// <see cref="AmountsHidden"/> is true every $ figure is null or empty: net P&amp;L, fees, average and largest win and loss
/// in $, the $ curves and the breakdowns' P&amp;L column. Counts, win rate, profit factor, %, R, account %, streaks,
/// drawdown in R and holding times always show.
/// </summary>
public sealed record JournalStatsDto(
    bool AmountsHidden,
    int Trades,
    int Wins,
    int Losses,
    int Breakevens,
    decimal? WinRate,
    int OpenTradesLeftOut,
    int PlannedTradesLeftOut,
    int TradesWithoutStop,
    int TradesWithR,
    IReadOnlyList<CurrencyTotalsDto> CurrencyTotals,
    decimal? ProfitFactor,
    decimal? AverageWinPercent,
    decimal? AverageLossPercent,
    decimal? LargestWinPercent,
    decimal? LargestLossPercent,
    decimal? AveragePnlPercent,
    decimal? LargestWinR,
    decimal? LargestLossR,
    decimal? AverageR,
    decimal? MedianR,
    decimal? ExpectancyR,
    decimal? TotalR,
    decimal? MaxDrawdownR,
    decimal? AccountPercent,
    TimeSpan? AverageHoldingWinners,
    TimeSpan? AverageHoldingLosers,
    int LongestWinStreak,
    int LongestLossStreak,
    IReadOnlyList<RBucket> RDistribution,
    IReadOnlyList<EquityPoint> RCurve,
    IReadOnlyDictionary<JournalBreakdownKind, IReadOnlyList<BreakdownRowDto>> Breakdowns)
{
    public string? LargestWinRTrade { get; init; }

    public string? LargestLossRTrade { get; init; }

    public string? LargestWinPercentTrade { get; init; }

    public string? LargestLossPercentTrade { get; init; }
}

/// <summary>The one place <see cref="JournalStatsDto"/> is built; nulls every $ figure when amounts are hidden.</summary>
public static class JournalStatsMapper
{
    public static JournalStatsDto Map(JournalStats stats, bool amountsHidden)
    {
        ArgumentNullException.ThrowIfNull(stats);
        var hide = amountsHidden;
        return new JournalStatsDto(
            hide,
            stats.Trades,
            stats.Wins,
            stats.Losses,
            stats.Breakevens,
            stats.WinRate,
            stats.OpenTradesLeftOut,
            stats.PlannedTradesLeftOut,
            stats.TradesWithoutStop,
            stats.TradesWithR,
            stats.Currencies.Select(c => new CurrencyTotalsDto(
                c.CurrencyCode,
                c.Trades,
                c.Wins,
                c.Losses,
                hide ? null : c.NetPnl,
                hide ? null : c.Fees,
                hide ? null : c.AverageWin,
                hide ? null : c.AverageLoss,
                hide ? null : c.LargestWin,
                hide ? null : c.LargestLoss,
                c.ProfitFactor,
                hide ? [] : c.Curve)).ToList(),
            stats.ProfitFactor,
            stats.AverageWinPercent,
            stats.AverageLossPercent,
            stats.LargestWinPercent,
            stats.LargestLossPercent,
            stats.AveragePnlPercent,
            stats.LargestWinR,
            stats.LargestLossR,
            stats.AverageR,
            stats.MedianR,
            stats.ExpectancyR,
            stats.TotalR,
            stats.MaxDrawdownR,
            stats.AccountPercent,
            stats.AverageHoldingWinners,
            stats.AverageHoldingLosers,
            stats.LongestWinStreak,
            stats.LongestLossStreak,
            stats.RDistribution,
            stats.RCurve,
            stats.Breakdowns.ToDictionary(
                b => b.Key,
                b => (IReadOnlyList<BreakdownRowDto>)b.Value.Select(r => new BreakdownRowDto(
                    r.Key, r.Label, r.Trades, r.Wins, r.WinRate, r.AverageR, r.TotalR, hide ? [] : r.NetPnl, r.AccountPercent)).ToList()))
        {
            LargestWinRTrade = stats.LargestWinRTrade,
            LargestLossRTrade = stats.LargestLossRTrade,
            LargestWinPercentTrade = stats.LargestWinPercentTrade,
            LargestLossPercentTrade = stats.LargestLossPercentTrade,
        };
    }
}
