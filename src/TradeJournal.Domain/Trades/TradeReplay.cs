using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Trades;

/// <summary>A fill's values, used to check a sequence of fills before any of them is changed.</summary>
public readonly record struct FillState(
    FillSide Side,
    decimal Quantity,
    decimal Price,
    decimal Fees,
    DateTimeOffset ExecutedAtUtc,
    int Sequence,
    FillReason Reason = FillReason.Trade);

/// <summary>What replaying the fills in time order gives.</summary>
public sealed record ReplayResult(
    TradeStatus Status,
    decimal OpenQuantity,
    DateTimeOffset? OpenedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    decimal? FirstEntryPrice);

/// <summary>
/// Replays fills in time order (ties broken by creation order) and checks the invariants: the first fill opens in the
/// trade's direction, the position never crosses zero, and nothing comes after it is back at zero. For an option, no
/// fill is dated after the end of the expiration date in New York, and an expiry fill is at price 0 and closes the
/// whole position as the last fill.
/// </summary>
public static class TradeReplay
{
    public static FillSide EntrySide(TradeDirection direction) => direction == TradeDirection.Long ? FillSide.Buy : FillSide.Sell;

    public static FillSide ExitSide(TradeDirection direction) => direction == TradeDirection.Long ? FillSide.Sell : FillSide.Buy;

    public static IReadOnlyList<FillState> Order(IEnumerable<FillState> fills) =>
        fills.OrderBy(f => f.ExecutedAtUtc).ThenBy(f => f.Sequence).ToList();

    /// <param name="contract">The option contract, or null for a stock.</param>
    /// <exception cref="OversellException">An exit would take the position past zero.</exception>
    /// <exception cref="DomainException">Any other broken rule.</exception>
    public static ReplayResult Run(TradeDirection direction, IEnumerable<FillState> fills, OptionContract? contract = null)
    {
        ArgumentNullException.ThrowIfNull(fills);
        var ordered = Order(fills);
        if (ordered.Count == 0)
        {
            return new ReplayResult(TradeStatus.Planned, 0m, null, null, null);
        }

        if (contract is not null && ordered[^1].ExecutedAtUtc >= contract.Expiration.EndUtc)
        {
            throw new DomainException(ExpiredMessage(contract.Expiration));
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
        var closedByExpiry = false;
        foreach (var fill in ordered)
        {
            if (closedAt is not null)
            {
                throw new DomainException(closedByExpiry
                    ? "This option expired worthless, so it can't take another fill. Delete the expiry fill first."
                    : "This trade is closed at that time, so it can't take another fill. Start a new trade for a new position.");
            }

            if (fill.Side == entry)
            {
                if (fill.Reason == FillReason.Expired)
                {
                    throw new DomainException(ExpiryClosesMessage);
                }

                position += fill.Quantity;
            }
            else
            {
                if (fill.Quantity > position)
                {
                    throw new OversellException(direction, position, contracts: contract is not null);
                }

                position -= fill.Quantity;
                if (fill.Reason == FillReason.Expired && (fill.Price != 0m || position != 0m))
                {
                    throw new DomainException(ExpiryClosesMessage);
                }

                if (position == 0m)
                {
                    closedAt = fill.ExecutedAtUtc;
                    closedByExpiry = fill.Reason == FillReason.Expired;
                }
            }
        }

        var status = position == 0m ? TradeStatus.Closed : TradeStatus.Open;
        return new ReplayResult(status, position, first.ExecutedAtUtc, closedAt, first.Price);
    }

    /// <summary>The message for a fill dated after an option's expiration, for example "This option expired on 15 Jan 2027."</summary>
    public static string ExpiredMessage(OptionExpiration expiration)
    {
        ArgumentNullException.ThrowIfNull(expiration);
        return $"This option expired on {expiration.Text}.";
    }

    private const string ExpiryClosesMessage =
        "An expiry fill closes the whole position at 0 as the last fill. Delete the expiry fill to change the fills before it.";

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
