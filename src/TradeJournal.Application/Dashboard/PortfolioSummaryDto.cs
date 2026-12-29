namespace TradeJournal.Application.Dashboard;

/// <summary>
/// One portfolio's card. <see cref="StartingBalance"/>, <see cref="Balance"/>, <see cref="AllTimeNetPnl"/>,
/// <see cref="PeriodNetPnl"/> and <see cref="OpenRisk"/> are null while amounts are hidden. Exposure is only ever sent as a %.
/// </summary>
public sealed record PortfolioSummaryDto(
    Guid Id,
    string Name,
    string CurrencyCode,
    decimal? StartingBalance,
    decimal? Balance,
    decimal? AllTimeNetPnl,
    decimal? AllTimeReturnPercent,
    decimal? PeriodNetPnl,
    decimal? PeriodReturnPercent,
    int PeriodTrades,
    decimal? PeriodWinRate,
    decimal? PeriodTotalR,
    int OpenTrades,
    int OpenTradesWithoutStop,
    decimal? ExposurePercent,
    decimal? OpenRisk,
    decimal? OpenRiskPercent,
    bool HasTrades);
