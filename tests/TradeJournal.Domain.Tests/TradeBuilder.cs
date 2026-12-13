using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Tests;

internal static class TradeBuilder
{
    public static readonly Guid Owner = Guid.NewGuid();
    public static readonly Guid PortfolioId = Guid.NewGuid();

    /// <summary>Monday 2026-12-07 10:00 in New York (15:00 UTC).</summary>
    public static readonly DateTimeOffset T0 = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    /// <summary>A time well after every fill in the tests, so none is in the future.</summary>
    public static readonly DateTimeOffset Now = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static Trade Long(decimal? plannedEntry = 100m, TradeStyle? style = null) =>
        new(Owner, PortfolioId, Symbol.Create("AAPL"), TradeDirection.Long, style, Price.CreateOptional(plannedEntry), null, null, null, T0);

    public static Trade Short(decimal? plannedEntry = 50m, TradeStyle? style = null) =>
        new(Owner, PortfolioId, Symbol.Create("TSLA"), TradeDirection.Short, style, Price.CreateOptional(plannedEntry), null, null, null, T0);

    public static TradeFill Buy(this Trade trade, decimal quantity, decimal price, int minutes = 0, decimal fees = 0m) =>
        trade.AddFill(FillSide.Buy, Quantity.Create(quantity), Price.Create(price), fees, T0.AddMinutes(minutes), Now);

    public static TradeFill Sell(this Trade trade, decimal quantity, decimal price, int minutes = 0, decimal fees = 0m) =>
        trade.AddFill(FillSide.Sell, Quantity.Create(quantity), Price.Create(price), fees, T0.AddMinutes(minutes), Now);

    public static TargetInput Target(int number, decimal? price, decimal? percent) =>
        new(number, Price.CreateOptional(price), percent is { } p ? TargetPercent.Create(p) : null);
}
