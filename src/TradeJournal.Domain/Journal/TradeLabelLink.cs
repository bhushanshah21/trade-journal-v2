using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Journal;

/// <summary>
/// One of the owner's tags or mistakes on a trade. Added and removed only through <see cref="Trade.SetLabels"/> (and
/// removed by deleting the label), so each real change writes its own audit row.
/// </summary>
public sealed class TradeLabelLink : IAuditable, IOwnedByUser
{
    private TradeLabelLink()
    {
    }

    internal TradeLabelLink(Trade trade, TradeLabel label, DateTimeOffset nowUtc)
    {
        Id = Guid.CreateVersion7(nowUtc);
        TradeId = trade.Id;
        OwnerUserId = trade.OwnerUserId;
        LabelId = label.Id;
    }

    public Guid Id { get; private set; }

    public Guid TradeId { get; private set; }

    /// <summary>Copied from the trade, so audit rows and ownership checks know whose link this is.</summary>
    public Guid OwnerUserId { get; private set; }

    public Guid LabelId { get; private set; }
}
