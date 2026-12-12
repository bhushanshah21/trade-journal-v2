namespace TradeJournal.Domain.Common;

/// <summary>
/// Marks data that belongs to one user. Used for ownership checks and for hide-$ redaction
/// in the audit trail (the owner's preference decides whether money fields are shown).
/// </summary>
public interface IOwnedByUser
{
    Guid OwnerUserId { get; }
}
