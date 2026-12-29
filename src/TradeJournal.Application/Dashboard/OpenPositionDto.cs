using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Dashboard;

/// <summary>An open trade on the dashboard. <see cref="RealisedNetPnl"/> is null while amounts are hidden.</summary>
/// <param name="DaysToExpiration">Days from today's New York date to an option's expiration, negative once past it; null for a stock.</param>
public sealed record OpenPositionDto(
    Guid TradeId,
    Guid PortfolioId,
    string PortfolioName,
    string CurrencyCode,
    InstrumentType Instrument,
    string DisplayName,
    TradeDirection Direction,
    DateTimeOffset? OpenedAtUtc,
    TimeSpan? HoldingTime,
    decimal? ExposurePercent,
    decimal? OpenRiskPercent,
    bool RiskFree,
    bool HasStop,
    decimal? RealisedNetPnl,
    int? DaysToExpiration,
    bool PastExpiration);
