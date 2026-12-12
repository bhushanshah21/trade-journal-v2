using TradeJournal.Domain.Auditing;

namespace TradeJournal.Application.Auditing;

/// <summary>
/// Audit row as sent to the UI. When the owner hides dollar amounts, every [Money] property in
/// <see cref="BeforeJson"/> and <see cref="AfterJson"/> is already null and <see cref="MoneyRedacted"/> is true.
/// </summary>
public sealed record AuditEntryDto(
    long Id,
    DateTimeOffset OccurredAtUtc,
    Guid? UserId,
    string? UserName,
    AuditAction Action,
    string EntityType,
    string? EntityKey,
    string? BeforeJson,
    string? AfterJson,
    Guid? OwnerUserId,
    string? CorrelationId,
    string? IpAddress,
    bool MoneyRedacted);
