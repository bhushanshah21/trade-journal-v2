using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Trades;

/// <summary>
/// One execution of a trade: a buy or a sell of a quantity at a price, with fees. Changed only through <see cref="Trade"/>.
/// Quantity and fees are dollar amounts for hide-$ purposes, because a share count next to prices gives them away.
/// </summary>
public sealed class TradeFill : IAuditable, IOwnedByUser
{
    private TradeFill()
    {
    }

    internal TradeFill(
        Trade trade,
        int sequence,
        FillSide side,
        decimal quantity,
        decimal price,
        decimal fees,
        DateTimeOffset executedAtUtc,
        DateTimeOffset nowUtc,
        FillReason reason = FillReason.Trade)
    {
        Id = Guid.CreateVersion7(nowUtc);
        TradeId = trade.Id;
        OwnerUserId = trade.OwnerUserId;
        Sequence = sequence;
        CreatedAtUtc = nowUtc;
        Set(side, quantity, price, fees, executedAtUtc, reason);
    }

    public Guid Id { get; private set; }

    public Guid TradeId { get; private set; }

    /// <summary>Copied from the trade when the fill is created, so audit redaction knows whose amounts these are.</summary>
    public Guid OwnerUserId { get; private set; }

    public FillSide Side { get; private set; }

    [Money]
    public decimal Quantity { get; private set; }

    public decimal Price { get; private set; }

    [Money]
    public decimal Fees { get; private set; }

    /// <summary>Trade for an ordinary buy or sell; an option exit can also be Expired, Exercised or Assigned.</summary>
    public FillReason Reason { get; private set; }

    public DateTimeOffset ExecutedAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Creation order within the trade; breaks ties between fills with the same time.</summary>
    public int Sequence { get; private set; }

    internal void Set(FillSide side, decimal quantity, decimal price, decimal fees, DateTimeOffset executedAtUtc, FillReason reason)
    {
        if (price == 0m ? reason != FillReason.Expired : price < 0m)
        {
            throw new DomainException("A fill's price must be more than 0, except an expiry at 0.");
        }

        Reason = reason;
        Side = side;
        Quantity = quantity;
        Price = price;
        Fees = fees;
        ExecutedAtUtc = executedAtUtc.ToUniversalTime();
    }
}

/// <summary>
/// One stop level. The first row is the initial stop (kept for risk and the R-multiple); each later row is a move,
/// and the latest row is the active stop. Changed only through <see cref="Trade"/>.
/// </summary>
public sealed class TradeStop : IAuditable, IOwnedByUser
{
    private TradeStop()
    {
    }

    internal TradeStop(Trade trade, int sequence, decimal price, bool isInitial, DateTimeOffset nowUtc)
    {
        Id = Guid.CreateVersion7(nowUtc);
        TradeId = trade.Id;
        OwnerUserId = trade.OwnerUserId;
        Sequence = sequence;
        Price = price;
        IsInitial = isInitial;
        SetAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid TradeId { get; private set; }

    public Guid OwnerUserId { get; private set; }

    public decimal Price { get; private set; }

    public DateTimeOffset SetAtUtc { get; private set; }

    public bool IsInitial { get; private set; }

    /// <summary>Order of the stop history within the trade.</summary>
    public int Sequence { get; private set; }

    internal void Correct(decimal price) => Price = price;
}

/// <summary>A target: a price and the % of the position to exit there, numbered T1 to T10. Changed only through <see cref="Trade"/>.</summary>
public sealed class TradeTarget : IAuditable, IOwnedByUser
{
    public const int MinNumber = 1;
    public const int MaxNumber = 10;

    private TradeTarget()
    {
    }

    internal TradeTarget(Trade trade, int number, decimal price, decimal percent, DateTimeOffset nowUtc)
    {
        if (number is < MinNumber or > MaxNumber)
        {
            throw new DomainException($"Target numbers run from T{MinNumber} to T{MaxNumber}.");
        }

        Id = Guid.CreateVersion7(nowUtc);
        TradeId = trade.Id;
        OwnerUserId = trade.OwnerUserId;
        Number = number;
        Price = price;
        Percent = percent;
    }

    public Guid Id { get; private set; }

    public Guid TradeId { get; private set; }

    public Guid OwnerUserId { get; private set; }

    public int Number { get; private set; }

    public decimal Price { get; private set; }

    public decimal Percent { get; private set; }

    internal bool Set(decimal price, decimal percent)
    {
        if (Price == price && Percent == percent)
        {
            return false;
        }

        Price = price;
        Percent = percent;
        return true;
    }
}

/// <summary>A target row as entered: blank rows have neither a price nor a %.</summary>
public sealed record TargetInput(int Number, Price? Price, TargetPercent? Percent)
{
    public bool IsBlank => Price is null && Percent is null;
}

/// <summary>An exit would take the position past zero. <see cref="Held"/> is the position at that point.</summary>
public sealed class OversellException : DomainException
{
    public OversellException()
    {
    }

    public OversellException(string message)
        : base(message)
    {
    }

    public OversellException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <param name="contracts">True for an option, where the position is counted in contracts rather than shares.</param>
    public OversellException(TradeDirection direction, decimal held, bool contracts = false)
        : base(MessageWithoutQuantity(direction))
    {
        Direction = direction;
        Held = held;
        Contracts = contracts;
    }

    public TradeDirection Direction { get; }

    public decimal Held { get; }

    public bool Contracts { get; }

    /// <summary>The message used while dollar amounts are hidden: it leaves the share count out.</summary>
    public static string MessageWithoutQuantity(TradeDirection direction) =>
        direction == TradeDirection.Long ? "You can't sell more than you hold." : "You can't buy back more than you're short.";

    /// <summary>The message with the share count, for owners who show dollar amounts.</summary>
    public string MessageWithQuantity()
    {
        var held = Held.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
        var unit = !Contracts ? "shares" : Held == 1m ? "contract" : "contracts";
        return Direction == TradeDirection.Long
            ? $"You can't sell more than the {held} {unit} you hold."
            : $"You can't buy back more than the {held} {unit} you're short.";
    }
}
