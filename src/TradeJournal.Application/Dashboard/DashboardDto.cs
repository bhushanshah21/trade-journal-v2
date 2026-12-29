using TradeJournal.Application.Journal;
using TradeJournal.Domain.Dashboard;
using TradeJournal.Domain.Journal;

namespace TradeJournal.Application.Dashboard;

/// <summary>
/// The signed-in user's dashboard. Built only by <see cref="DashboardMapper"/>. While <see cref="AmountsHidden"/> is true every
/// money figure is null or empty; counts, %, R, ratios, the streak and the R curve always show.
/// </summary>
/// <param name="From">The first local calendar day of the period; null for all time.</param>
/// <param name="To">The last local calendar day of the period; null for all time.</param>
/// <param name="OpenPositions">The first open trades, oldest opened first; <paramref name="OpenPositionsTotal"/> counts them all.</param>
/// <param name="Attention">Only the kinds that have trades.</param>
/// <param name="CurrencyCurves">One $ equity curve per currency; empty while amounts are hidden.</param>
/// <param name="RecentlyClosed">The latest closed trades, whatever the period.</param>
public sealed record DashboardDto(
    bool AmountsHidden,
    DashboardPeriod Period,
    DateOnly? From,
    DateOnly? To,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    DashboardHeadlineDto Headline,
    IReadOnlyList<PortfolioSummaryDto> Portfolios,
    DashboardTotalsDto Totals,
    IReadOnlyList<OpenPositionDto> OpenPositions,
    int OpenPositionsTotal,
    IReadOnlyList<AttentionGroupDto> Attention,
    IReadOnlyList<EquityPoint> RCurve,
    IReadOnlyList<CurrencyCurveDto> CurrencyCurves,
    IReadOnlyList<JournalCardDto> RecentlyClosed,
    IReadOnlyList<BreakdownRowDto> TopSetups,
    CurrentStreakDto CurrentStreak);
