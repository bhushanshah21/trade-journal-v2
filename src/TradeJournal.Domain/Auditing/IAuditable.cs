namespace TradeJournal.Domain.Auditing;

/// <summary>
/// Marker for entities whose create, update and delete must write an <see cref="AuditEntry"/>
/// in the same transaction.
/// </summary>
public interface IAuditable
{
}
