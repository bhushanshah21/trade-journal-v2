using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Auditing;
using TradeJournal.Domain.Auditing;
using TradeJournal.Infrastructure.Persistence;

namespace TradeJournal.Infrastructure.Auditing;

internal sealed class AuditQueryService(IDbContextFactory<AppDbContext> contextFactory) : IAuditQueryService
{
    public async Task<PagedResult<AuditEntry>> QueryAsync(AuditEntryFilter filter, int pageIndex, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var query = context.AuditEntries.AsNoTracking();
        if (filter.FromUtc is { } from)
        {
            var fromUtc = from.ToUniversalTime();
            query = query.Where(e => e.OccurredAtUtc >= fromUtc);
        }

        if (filter.ToUtc is { } to)
        {
            var toUtc = to.ToUniversalTime();
            query = query.Where(e => e.OccurredAtUtc <= toUtc);
        }

        if (filter.UserId is { } userId)
        {
            query = query.Where(e => e.UserId == userId);
        }

        if (!string.IsNullOrWhiteSpace(filter.EntityType))
        {
            query = query.Where(e => e.EntityType == filter.EntityType);
        }

        if (filter.Action is { } action)
        {
            query = query.Where(e => e.Action == action);
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query
            .OrderByDescending(e => e.OccurredAtUtc)
            .ThenByDescending(e => e.Id)
            .Skip(pageIndex * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new PagedResult<AuditEntry>(items, total, pageIndex, pageSize);
    }

    public async Task<AuditEntry?> GetAsync(long id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.AuditEntries.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The entity types in the audit trail, plus every audited Domain type (for example Trade, TradeFill, TradeStop and
    /// TradeTarget) so the filter offers them before the first row of each kind exists.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetEntityTypesAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var stored = await context.AuditEntries.AsNoTracking()
            .Select(e => e.EntityType)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return stored.Union(AuditedDomainTypes, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
    }

    private static readonly string[] AuditedDomainTypes = typeof(IAuditable).Assembly.GetTypes()
        .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IAuditable).IsAssignableFrom(t))
        .Select(t => t.Name)
        .ToArray();
}
