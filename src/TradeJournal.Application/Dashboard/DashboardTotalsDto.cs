using TradeJournal.Domain.Journal;

namespace TradeJournal.Application.Dashboard;

/// <summary>The scope's combined figures.</summary>
/// <param name="PeriodNetPnl">One amount for each currency of the scope's portfolios; empty while amounts are hidden.</param>
public sealed record DashboardTotalsDto(
    int PeriodTrades,
    decimal? PeriodWinRate,
    decimal? PeriodTotalR,
    IReadOnlyList<CurrencyAmount> PeriodNetPnl,
    int OpenTrades,
    int OpenTradesWithoutStop);
