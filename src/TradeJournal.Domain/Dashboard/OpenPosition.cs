namespace TradeJournal.Domain.Dashboard;

/// <summary>
/// The size and the risk of what is still held in an open trade. Dollar figures are scaled by the contract multiplier and
/// leave fees out. Percentages are of the portfolio's starting balance and null without a usable one.
/// </summary>
/// <param name="Exposure">Open quantity x average entry x multiplier.</param>
/// <param name="OpenRisk">What is lost if the active stop is hit; 0 when <paramref name="RiskFree"/>, null without a stop.</param>
/// <param name="RiskFree">True when the active stop is at or past the entry.</param>
public sealed record OpenPosition(
    decimal OpenQuantity,
    decimal Exposure,
    decimal? ExposurePercent,
    decimal? OpenRisk,
    decimal? OpenRiskPercent,
    bool RiskFree,
    bool HasStop);
