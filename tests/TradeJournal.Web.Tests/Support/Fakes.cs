using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Settings;
using TradeJournal.Application.Users;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;

namespace TradeJournal.Web.Tests.Support;

public sealed class FakeCurrentUser(Guid id, params string[] roles) : ICurrentUser
{
    public bool IsAuthenticated => true;

    public Guid? UserId => id;

    public string? UserName => "tester@example.com";

    public IReadOnlyCollection<string> Roles => roles;

    public string CorrelationId => "test";

    public string? IpAddress => null;

    public bool IsInRole(string role) => roles.Contains(role);
}

/// <summary>The stored access of the signed-in test user matches their claims.</summary>
public sealed class ClaimsUserAccess(ICurrentUser user) : IUserAccessReader
{
    public Task<UserAccess?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<UserAccess?>(userId == user.UserId ? new UserAccess(false, user.Roles) : null);
}

public sealed class InMemorySettings : IAppSettingsRepository
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

    public Task<string?> GetValueAsync(string key, CancellationToken cancellationToken) =>
        Task.FromResult(Values.TryGetValue(key, out var v) ? v : null);

    public Task SetValueAsync(string key, string value, CancellationToken cancellationToken)
    {
        Values[key] = value;
        return Task.CompletedTask;
    }
}

public sealed class InMemoryPreferences : IUserPreferencesRepository
{
    public Dictionary<Guid, bool> Hide { get; } = [];

    public Task<bool> GetHideDollarAmountsAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Hide.TryGetValue(userId, out var h) && h);

    public Task<IReadOnlyDictionary<Guid, bool>> GetHideDollarAmountsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, bool>>(userIds.ToDictionary(id => id, id => Hide.TryGetValue(id, out var h) && h));

    public Task SetHideDollarAmountsAsync(Guid userId, bool hide, CancellationToken cancellationToken)
    {
        Hide[userId] = hide;
        return Task.CompletedTask;
    }
}

public sealed class InMemoryAudit : IAuditQueryService
{
    public List<AuditEntry> Entries { get; } = [];

    public Task<PagedResult<AuditEntry>> QueryAsync(AuditEntryFilter filter, int pageIndex, int pageSize, CancellationToken cancellationToken) =>
        Task.FromResult(new PagedResult<AuditEntry>(Entries.Skip(pageIndex * pageSize).Take(pageSize).ToList(), Entries.Count, pageIndex, pageSize));

    public Task<AuditEntry?> GetAsync(long id, CancellationToken cancellationToken) =>
        Task.FromResult(Entries.FirstOrDefault());

    public Task<IReadOnlyList<string>> GetEntityTypesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(Entries.Select(e => e.EntityType).Distinct().ToList());
}

public sealed class NoUsers : IUserAdminService
{
    public Task<IReadOnlyList<UserSummaryDto>> ListUsersAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<UserSummaryDto>>([]);

    public Task<UserSummaryDto?> FindUserAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<UserSummaryDto?>(null);

    public Task<int> CountUsersInRoleAsync(string role, CancellationToken cancellationToken) => Task.FromResult(0);

    public Task AddToRoleAsync(Guid userId, string role, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task RemoveFromRoleAsync(Guid userId, string role, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<bool> RemoveFromRoleUnlessLastAsync(Guid userId, string role, CancellationToken cancellationToken) => Task.FromResult(true);

    public Task LockAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task UnlockAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>A future money-bearing entity, used to prove the audit dialog never renders redacted amounts.</summary>
public sealed class FakePosition : IAuditable, IOwnedByUser
{
    public Guid OwnerUserId { get; set; }

    public string Name { get; set; } = string.Empty;

    [Money]
    public decimal MarketValue { get; set; }
}
