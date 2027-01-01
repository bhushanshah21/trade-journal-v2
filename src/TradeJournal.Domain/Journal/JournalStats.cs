using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Journal;

/// <summary>One trade for <see cref="JournalStatsCalculator"/>: the trade, its figures and its portfolio's details.</summary>
public sealed record JournalStatsTrade(
    Trade Trade,
    TradeMetrics Metrics,
    Guid PortfolioId,
    string PortfolioName,
    string CurrencyCode,
    decimal? StartingBalance);

/// <summary>A point of an equity curve: the running total after the trade that closed at <see cref="ClosedAtUtc"/>.</summary>
public sealed record EquityPoint(DateTimeOffset ClosedAtUtc, decimal Value);

/// <summary>
/// A bucket of the R distribution. A bucket includes its lower edge: <see cref="From"/> &lt;= R &lt; <see cref="To"/>;
/// null means open-ended.
/// </summary>
public sealed record RBucket(string Label, decimal? From, decimal? To, int Count);

/// <summary>An amount in one currency. Money is never added across currencies.</summary>
public sealed record CurrencyAmount(string CurrencyCode, decimal Amount);

/// <summary>
/// The money figures of the closed trades in one currency. <see cref="ProfitFactor"/> is null when there are no losses.
/// Averages and largest values are null when there are no wins (or no losses).
/// </summary>
public sealed record CurrencyStats(
    string CurrencyCode,
    int Trades,
    int Wins,
    int Losses,
    decimal NetPnl,
    decimal Fees,
    decimal? AverageWin,
    decimal? AverageLoss,
    decimal? LargestWin,
    decimal? LargestLoss,
    decimal? ProfitFactor,
    IReadOnlyList<EquityPoint> Curve);

/// <summary>What a breakdown table groups by.</summary>
public enum JournalBreakdownKind
{
    Setup,
    Tag,
    Mistake,
    Portfolio,
    Instrument,
    Direction,
    Style,
    Rating,
    Month,
    Weekday,
}

/// <summary>
/// A row of a breakdown table. R figures use trades with a stop only and are null without one. Net P&amp;L is per
/// currency. <see cref="AccountPercent"/> (net P&amp;L / starting balance) is only set on portfolio rows.
/// </summary>
public sealed record BreakdownRow(
    string Key,
    string Label,
    int Trades,
    int Wins,
    decimal WinRate,
    decimal? AverageR,
    decimal? TotalR,
    IReadOnlyList<CurrencyAmount> NetPnl,
    decimal? AccountPercent = null);

/// <summary>
/// Every figure of the stats page for the closed trades given. Null means "can't be computed" (no losses for profit factor,
/// no trades with a stop for R figures, more than one currency for the combined profit factor, more than one portfolio
/// for the headline account %).
/// </summary>
public sealed record JournalStats(
    int Trades,
    int Wins,
    int Losses,
    int Breakevens,
    decimal? WinRate,
    int OpenTradesLeftOut,
    int PlannedTradesLeftOut,
    int TradesWithoutStop,
    int TradesWithR,
    IReadOnlyList<CurrencyStats> Currencies,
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
    IReadOnlyDictionary<JournalBreakdownKind, IReadOnlyList<BreakdownRow>> Breakdowns)
{
    /// <summary>The trade with <see cref="LargestWinR"/> (its contract label or symbol).</summary>
    public string? LargestWinRTrade { get; init; }

    /// <summary>The trade with <see cref="LargestLossR"/>.</summary>
    public string? LargestLossRTrade { get; init; }

    /// <summary>The trade with <see cref="LargestWinPercent"/>; can differ from the largest win by R.</summary>
    public string? LargestWinPercentTrade { get; init; }

    /// <summary>The trade with <see cref="LargestLossPercent"/>.</summary>
    public string? LargestLossPercentTrade { get; init; }
}
