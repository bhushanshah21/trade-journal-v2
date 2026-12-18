using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Web.Tests.Support;

/// <summary>Builds trades for the journal, stats and filter page tests.</summary>
internal static class JournalTrades
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    /// <summary>A planned long with no fills.</summary>
    public static Trade Planned(Guid owner, Guid portfolioId, string symbol, DateTimeOffset? at = null, string? setup = null, string? notes = null) =>
        new(owner, portfolioId, Symbol.Create(symbol), TradeDirection.Long, null, Price.Create(100m), setup, notes, null, at ?? T0);

    /// <summary>A long bought at 100 (100 shares, no fees) and still open.</summary>
    public static Trade Open(Guid owner, Guid portfolioId, string symbol, DateTimeOffset? at = null, decimal? stop = 95m)
    {
        var when = at ?? T0;
        var trade = Planned(owner, portfolioId, symbol, when);
        trade.AddFill(FillSide.Buy, Quantity.Create(100m), Price.Create(100m), 0m, when, when);
        if (stop is { } s)
        {
            trade.SetInitialStop(Price.Create(s), when);
        }

        return trade;
    }

    /// <summary>
    /// A long of <paramref name="quantity"/> shares bought at 100 and sold at <paramref name="exit"/> an hour later, with no
    /// fees, so net P&amp;L is (exit - 100) x quantity; with the default stop at 95 and 100 shares, R is (exit - 100) / 5.
    /// </summary>
    public static Trade Closed(
        Guid owner,
        Guid portfolioId,
        string symbol,
        decimal exit,
        DateTimeOffset? at = null,
        decimal? stop = 95m,
        decimal quantity = 100m,
        string? setup = null,
        string? notes = null)
    {
        var when = at ?? T0;
        var trade = Planned(owner, portfolioId, symbol, when, setup, notes);
        trade.AddFill(FillSide.Buy, Quantity.Create(quantity), Price.Create(100m), 0m, when, when);
        if (stop is { } s)
        {
            trade.SetInitialStop(Price.Create(s), when);
        }

        trade.AddFill(FillSide.Sell, Quantity.Create(quantity), Price.Create(exit), 0m, when.AddHours(1), when.AddHours(1));
        return trade;
    }

    /// <summary>Puts the labels on the trade.</summary>
    public static Trade WithLabels(this Trade trade, params TradeLabel[] labels)
    {
        trade.SetLabels(labels, trade.UpdatedAtUtc);
        return trade;
    }
}
