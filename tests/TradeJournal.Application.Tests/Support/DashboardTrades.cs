using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests.Support;

/// <summary>Builds stored trades for the dashboard tests: longs of 10 bought at 100 with 1.25 fees a fill and a stop at 90.</summary>
internal static class DashboardTrades
{
    public static Trade Open(Guid owner, Guid portfolioId, DateTimeOffset at, string symbol = "AAPL", decimal? stop = 90m, string? setup = null)
    {
        var trade = new Trade(owner, portfolioId, Symbol.Create(symbol), TradeDirection.Long, null, null, setup, null, null, at);
        trade.AddFill(FillSide.Buy, Quantity.Create(10m), Price.Create(100m), 1.25m, at, at);
        trade.SetInitialStop(Price.CreateOptional(stop), at);
        return trade;
    }

    /// <summary>Closed an hour after <paramref name="at"/>.</summary>
    public static Trade Closed(Guid owner, Guid portfolioId, DateTimeOffset at, decimal exit, string symbol = "AAPL", string? setup = null)
    {
        var trade = Open(owner, portfolioId, at, symbol, setup: setup);
        trade.AddFill(FillSide.Sell, Quantity.Create(10m), Price.Create(exit), 1.25m, at.AddHours(1), at.AddHours(1));
        return trade;
    }
}
