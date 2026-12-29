using TradeJournal.Domain.Journal;

namespace TradeJournal.Domain.Dashboard;

/// <summary>Everything the dashboard shows, from <see cref="DashboardCalculator"/>.</summary>
/// <param name="Period">The stats of the trades closed in the period, the same as the stats page gives for those dates.</param>
/// <param name="Portfolios">One summary per portfolio, by name.</param>
/// <param name="OpenPositions">The first open trades, oldest opened first; <paramref name="OpenPositionsTotal"/> counts them all.</param>
/// <param name="Attention">Only the kinds that have trades, in the order of <see cref="AttentionKind"/>.</param>
/// <param name="RecentlyClosed">The latest closed trades whatever the period, newest first.</param>
/// <param name="TopSetups">The period's setups with the highest total R.</param>
public sealed record Dashboard(
    JournalStats Period,
    IReadOnlyList<PortfolioSummary> Portfolios,
    DashboardTotals Totals,
    IReadOnlyList<OpenPositionRow> OpenPositions,
    int OpenPositionsTotal,
    IReadOnlyList<AttentionGroup> Attention,
    IReadOnlyList<JournalStatsTrade> RecentlyClosed,
    IReadOnlyList<BreakdownRow> TopSetups,
    CurrentStreak CurrentStreak);
