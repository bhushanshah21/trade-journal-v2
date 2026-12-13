namespace TradeJournal.Domain.Trades;

/// <summary>What was traded. Only stocks for now; the options milestone adds Option without a data change.</summary>
public enum InstrumentType
{
    Stock,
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
