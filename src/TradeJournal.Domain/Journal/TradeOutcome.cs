using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Journal;

/// <summary>How a closed trade ended, by net P&amp;L after fees: above 0 a win, below 0 a loss, exactly 0 breakeven.</summary>
public enum TradeOutcome
{
    Win,
    Loss,
    Breakeven,
}

public static class TradeOutcomes
{
    /// <summary>The outcome by the sign of net P&amp;L, so it works with amounts hidden.</summary>
    public static TradeOutcome Of(TradeMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        return metrics.NetPnl switch
        {
            > 0m => TradeOutcome.Win,
            < 0m => TradeOutcome.Loss,
            _ => TradeOutcome.Breakeven,
        };
    }

    /// <summary>The outcome of a closed trade, or null for a planned or open one (which has no outcome yet).</summary>
    public static TradeOutcome? ForClosed(Trade trade, TradeMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(trade);
        return trade.Status == TradeStatus.Closed ? Of(metrics) : null;
    }
}
