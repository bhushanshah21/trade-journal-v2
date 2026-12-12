namespace TradeJournal.Domain.Common;

/// <summary>
/// Data that is never hard-deleted by the app. Deleting sets <see cref="IsDeleted"/>; the row stays, is hidden by a
/// query filter, and can be restored. The audit trail records the flip as Delete or Restore.
/// </summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; }

    DateTimeOffset? DeletedAtUtc { get; }

    Guid? DeletedByUserId { get; }
}
