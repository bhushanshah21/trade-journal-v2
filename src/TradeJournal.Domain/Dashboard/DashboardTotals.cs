using TradeJournal.Domain.Journal;

namespace TradeJournal.Domain.Dashboard;

/// <summary>
/// The whole scope's figures. Counts, win rate and R combine every portfolio. Net P&amp;L has one amount for each currency of
/// the scope's portfolios (0 when nothing closed) and is never added across currencies. There is no combined return %, because
/// percentages of different starting balances can't be added.
/// </summary>
public sealed record DashboardTotals(
    int PeriodTrades,
    decimal? PeriodWinRate,
    decimal? PeriodTotalR,
    IReadOnlyList<CurrencyAmount> PeriodNetPnl,
    int OpenTrades,
    int OpenTradesWithoutStop);
