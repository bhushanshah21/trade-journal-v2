using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Trades;

/// <summary>A fill's values, used to check a sequence of fills before any of them is changed.</summary>
public readonly record struct FillState(FillSide Side, decimal Quantity, decimal Price, decimal Fees, DateTimeOffset ExecutedAtUtc, int Sequence);

/// <summary>What replaying the fills in time order gives.</summary>
public sealed record ReplayResult(
    TradeStatus Status,
    decimal OpenQuantity,
    DateTimeOffset? OpenedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    decimal? FirstEntryPrice);

/// <summary>
/// Replays fills in time order (ties broken by creation order) and checks the invariants: the first fill opens in the
/// trade's direction, the position never crosses zero, and nothing comes after it is back at zero.
/// </summary>
public static class TradeReplay
{
    public static FillSide EntrySide(TradeDirection direction) => direction == TradeDirection.Long ? FillSide.Buy : FillSide.Sell;

    public static FillSide ExitSide(TradeDirection direction) => direction == TradeDirection.Long ? FillSide.Sell : FillSide.Buy;

    public static IReadOnlyList<FillState> Order(IEnumerable<FillState> fills) =>
        fills.OrderBy(f => f.ExecutedAtUtc).ThenBy(f => f.Sequence).ToList();

    /// <exception cref="OversellException">An exit would take the position past zero.</exception>
    /// <exception cref="DomainException">Any other broken rule.</exception>
    public static ReplayResult Run(TradeDirection direction, IEnumerable<FillState> fills)
    {
        ArgumentNullException.ThrowIfNull(fills);
        var ordered = Order(fills);
        if (ordered.Count == 0)
        {
            return new ReplayResult(TradeStatus.Planned, 0m, null, null, null);
        }

        var entry = EntrySide(direction);
        var first = ordered[0];
        if (first.Side != entry)
        {
            throw new DomainException(direction == TradeDirection.Long
                ? "A long trade starts with a buy, so a sell can't come before the first buy."
                : "A short trade starts with a sell, so a buy can't come before the first sell.");
        }

        var position = 0m;
        DateTimeOffset? closedAt = null;
        foreach (var fill in ordered)
        {
            if (closedAt is not null)
            {
                throw new DomainException("This trade is closed at that time, so it can't take another fill. Start a new trade for a new position.");
            }

            if (fill.Side == entry)
            {
                position += fill.Quantity;
            }
            else
            {
                if (fill.Quantity > position)
                {
                    throw new OversellException(direction, position);
                }

                position -= fill.Quantity;
                if (position == 0m)
                {
                    closedAt = fill.ExecutedAtUtc;
                }
            }
        }

        var status = position == 0m ? TradeStatus.Closed : TradeStatus.Open;
        return new ReplayResult(status, position, first.ExecutedAtUtc, closedAt, first.Price);
    }

    /// <summary>The open position just after every fill at or before <paramref name="atUtc"/>; fills must already be valid.</summary>
    public static decimal OpenQuantityAt(TradeDirection direction, IEnumerable<FillState> fills, DateTimeOffset atUtc)
    {
        ArgumentNullException.ThrowIfNull(fills);
        var entry = EntrySide(direction);
        return Order(fills)
            .Where(f => f.ExecutedAtUtc <= atUtc)
            .Sum(f => f.Side == entry ? f.Quantity : -f.Quantity);
    }
}
