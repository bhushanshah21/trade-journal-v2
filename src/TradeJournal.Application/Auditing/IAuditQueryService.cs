using TradeJournal.Domain.Auditing;

namespace TradeJournal.Application.Auditing;

public sealed record AuditEntryFilter(
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    Guid? UserId = null,
    string? EntityType = null,
    AuditAction? Action = null);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int PageIndex, int PageSize);

/// <summary>Read-only access to the audit trail. Results are newest first.</summary>
public interface IAuditQueryService
{
    Task<PagedResult<AuditEntry>> QueryAsync(AuditEntryFilter filter, int pageIndex, int pageSize, CancellationToken cancellationToken);

    Task<AuditEntry?> GetAsync(long id, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> GetEntityTypesAsync(CancellationToken cancellationToken);
}
