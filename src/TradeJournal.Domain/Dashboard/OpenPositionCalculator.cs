using TradeJournal.Domain.Common;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Dashboard;

/// <summary>
/// Exposure and open risk of an open trade. Pure, no I/O. Unlike the size % (which uses the total entry cost), exposure falls
/// as the trade scales out, and unlike the initial risk, open risk follows the active stop.
/// </summary>
public static class OpenPositionCalculator
{
    public const string NotOpenMessage = "Only an open trade has an open position.";

    public static OpenPosition Calculate(Trade trade, TradeMetrics metrics, decimal? startingBalance)
    {
        ArgumentNullException.ThrowIfNull(trade);
        ArgumentNullException.ThrowIfNull(metrics);
        if (trade.Status != TradeStatus.Open || metrics.AverageEntry is not { } entry)
        {
            throw new DomainException(NotOpenMessage);
        }

        var exposure = metrics.OpenQuantity * entry * trade.Multiplier;
        decimal? risk = null;
        var riskFree = false;
        if (metrics.ActiveStop is { } stop)
        {
            var perShare = trade.Direction == TradeDirection.Long ? entry - stop : stop - entry;
            riskFree = perShare <= 0m;
            risk = riskFree ? 0m : perShare * metrics.OpenQuantity * trade.Multiplier;
        }

        return new OpenPosition(
            metrics.OpenQuantity,
            exposure,
            PercentOf(exposure, startingBalance),
            risk,
            PercentOf(risk, startingBalance),
            riskFree,
            metrics.ActiveStop is not null);
    }

    /// <summary>An amount as a % of the starting balance; null without an amount or a balance above 0.</summary>
    internal static decimal? PercentOf(decimal? amount, decimal? startingBalance) =>
        amount is { } a && startingBalance is { } balance && balance > 0m ? a / balance * 100m : null;
}
