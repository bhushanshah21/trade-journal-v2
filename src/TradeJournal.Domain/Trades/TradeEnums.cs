namespace TradeJournal.Domain.Trades;

/// <summary>What was traded: shares of a stock, or a single-leg option (one call or one put).</summary>
public enum InstrumentType
{
    Stock,
    Option,
}

/// <summary>A call (the right to buy the underlying at the strike) or a put (the right to sell it).</summary>
public enum OptionType
{
    Call,
    Put,
}

/// <summary>
/// Why a fill happened. Trade is an ordinary buy or sell (the only reason for stocks). An option exit can also be the
/// option expiring worthless, the holder exercising a bought option, or the writer being assigned on a sold option.
/// </summary>
public enum FillReason
{
    Trade,
    Expired,
    Exercised,
    Assigned,
}

/// <summary>Long opens with a buy and exits with sells; short opens with a sell and exits with buys.</summary>
public enum TradeDirection
{
    Long,
    Short,
}

/// <summary>A label: Day or Swing.</summary>
public enum TradeStyle
{
    Day,
    Swing,
}

/// <summary>Derived from the fills: no fills is Planned, an open position is Open, a position back at zero is Closed.</summary>
public enum TradeStatus
{
    Planned,
    Open,
    Closed,
}

public enum FillSide
{
    Buy,
    Sell,
}
