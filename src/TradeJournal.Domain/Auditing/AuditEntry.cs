namespace TradeJournal.Domain.Auditing;

/// <summary>
/// One append-only audit row. Created once and never modified: there are no public setters,
/// and the database rejects UPDATE, DELETE and TRUNCATE on the table.
/// </summary>
public sealed class AuditEntry
{
    private AuditEntry()
    {
    }

    public long Id { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    /// <summary>The actor. Null for anonymous events (failed login with an unknown email) and the system.</summary>
    public Guid? UserId { get; private set; }

    public string? UserName { get; private set; }

    public AuditAction Action { get; private set; }

    public string EntityType { get; private set; } = string.Empty;

    public string? EntityKey { get; private set; }

    public string? BeforeJson { get; private set; }

    public string? AfterJson { get; private set; }

    /// <summary>Whose data this is; drives hide-$ redaction.</summary>
    public Guid? OwnerUserId { get; private set; }

    public string? CorrelationId { get; private set; }

    public string? IpAddress { get; private set; }

    public static AuditEntry Create(
        DateTimeOffset occurredAtUtc,
        AuditAction action,
        string entityType,
        string? entityKey,
        Guid? userId,
        string? userName,
        string? beforeJson,
        string? afterJson,
        Guid? ownerUserId,
        string? correlationId,
        string? ipAddress)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);

        return new AuditEntry
        {
            OccurredAtUtc = occurredAtUtc.ToUniversalTime(),
            Action = action,
            EntityType = entityType,
            EntityKey = entityKey,
            UserId = userId,
            UserName = userName,
            BeforeJson = beforeJson,
            AfterJson = afterJson,
            OwnerUserId = ownerUserId,
            CorrelationId = correlationId,
            IpAddress = ipAddress,
        };
    }
}
