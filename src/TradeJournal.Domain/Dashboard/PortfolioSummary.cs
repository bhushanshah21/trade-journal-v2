namespace TradeJournal.Domain.Dashboard;

/// <summary>
/// One portfolio's figures. The balance is the starting balance plus all realised net P&amp;L, partial exits of open trades
/// included; deposits and withdrawals aren't modelled. Percentages are of the starting balance. Trades without a stop are
/// left out of the open risk and counted in <see cref="OpenTradesWithoutStop"/>.
/// </summary>
public sealed record PortfolioSummary(
    DashboardPortfolio Portfolio,
    decimal Balance,
    decimal AllTimeNetPnl,
    decimal? AllTimeReturnPercent,
    decimal PeriodNetPnl,
    decimal? PeriodReturnPercent,
    int PeriodTrades,
    decimal? PeriodWinRate,
    decimal? PeriodTotalR,
    int OpenTrades,
    int OpenTradesWithoutStop,
    decimal? ExposurePercent,
    decimal OpenRisk,
    decimal? OpenRiskPercent,
    bool HasTrades);
