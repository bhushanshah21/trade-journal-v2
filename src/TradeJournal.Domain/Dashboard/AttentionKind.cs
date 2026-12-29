namespace TradeJournal.Domain.Dashboard;

/// <summary>Why a trade is on the dashboard's "Needs attention" list. A trade can be there for more than one reason.</summary>
public enum AttentionKind
{
    /// <summary>Open without a stop.</summary>
    NoStop,

    /// <summary>An option still open after its expiration date.</summary>
    PastExpiration,

    /// <summary>An open option that expires today or within the next 7 days.</summary>
    ExpiringSoon,

    /// <summary>Closed in the period with no rating and no notes.</summary>
    NotReviewed,
}
