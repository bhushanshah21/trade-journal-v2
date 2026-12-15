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

    /// <summary>The usual expiration in the option tests: Friday 2027-01-15.</summary>
    public static readonly DateOnly Expiry = new(2027, 1, 15);

    public static OptionContract Contract(OptionType type, decimal strike, DateOnly? expiration = null, int multiplier = 100) =>
        new(type, Strike.Create(strike), OptionExpiration.FromStored(expiration ?? Expiry), ContractMultiplier.Create(multiplier));

    /// <summary>A bought call on AAPL, strike 200, expiring 2027-01-15, multiplier 100.</summary>
    public static Trade LongCall(decimal? plannedEntry = 5m, TradeStyle? style = null, DateOnly? expiration = null, int multiplier = 100) =>
        new(Owner, PortfolioId, Symbol.Create("AAPL"), TradeDirection.Long, style, Price.CreateOptional(plannedEntry), null, null, null, T0,
            InstrumentType.Option, Contract(OptionType.Call, 200m, expiration, multiplier));

    /// <summary>A sold put on SPY, strike 500, expiring 2027-01-15, multiplier 100.</summary>
    public static Trade ShortPut(decimal? plannedEntry = 4m, TradeStyle? style = null, DateOnly? expiration = null) =>
        new(Owner, PortfolioId, Symbol.Create("SPY"), TradeDirection.Short, style, Price.CreateOptional(plannedEntry), null, null, null, T0,
            InstrumentType.Option, Contract(OptionType.Put, 500m, expiration));

    public static TradeFill Buy(this Trade trade, decimal quantity, decimal price, int minutes = 0, decimal fees = 0m) =>
        trade.AddFill(FillSide.Buy, Quantity.Create(quantity), Price.Create(price), fees, T0.AddMinutes(minutes), Now);

    public static TradeFill Sell(this Trade trade, decimal quantity, decimal price, int minutes = 0, decimal fees = 0m) =>
        trade.AddFill(FillSide.Sell, Quantity.Create(quantity), Price.Create(price), fees, T0.AddMinutes(minutes), Now);

    public static TargetInput Target(int number, decimal? price, decimal? percent) =>
        new(number, Price.CreateOptional(price), percent is { } p ? TargetPercent.Create(p) : null);
}
