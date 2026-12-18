using Microsoft.Extensions.DependencyInjection;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Settings;
using TradeJournal.Application.Users;
using TradeJournal.Domain.Auditing;

namespace TradeJournal.Application.Tests.Support;

public sealed class FakeCurrentUser : ICurrentUser
{
    public static FakeCurrentUser Anonymous => new() { IsAuthenticated = false, UserId = null };

    public static FakeCurrentUser Admin(Guid? id = null) => new() { UserId = id ?? Guid.NewGuid(), UserName = "admin@example.com", Roles = ["Admin", "User"] };

    public static FakeCurrentUser User(Guid? id = null) => new() { UserId = id ?? Guid.NewGuid(), UserName = "user@example.com", Roles = ["User"] };

    public bool IsAuthenticated { get; init; } = true;

    public Guid? UserId { get; init; }

    public string? UserName { get; init; }

    public IReadOnlyCollection<string> Roles { get; init; } = [];

    public string CorrelationId { get; init; } = "test";

    public string? IpAddress { get; init; }

    public bool IsInRole(string role) => Roles.Contains(role);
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

public sealed class InMemoryUsers : IUserAdminService
{
    public Dictionary<Guid, (string Email, HashSet<string> Roles, bool Locked)> Users { get; } = [];

    /// <summary>Accounts that no longer exist in the store.</summary>
    public HashSet<Guid> Deleted { get; } = [];

    public int Calls { get; private set; }

    public Guid Add(string email, params string[] roles)
    {
        var id = Guid.NewGuid();
        Users[id] = (email, roles.ToHashSet(), false);
        return id;
    }

    public Task<IReadOnlyList<UserSummaryDto>> ListUsersAsync(CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<UserSummaryDto>>(Users.Select(u => Dto(u.Key)).ToList());
    }

    public Task<UserSummaryDto?> FindUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Users.ContainsKey(userId) ? Dto(userId) : null);

    public Task<int> CountUsersInRoleAsync(string role, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Values.Count(u => u.Roles.Contains(role)));

    public Task AddToRoleAsync(Guid userId, string role, CancellationToken cancellationToken)
    {
        Calls++;
        Users[userId].Roles.Add(role);
        return Task.CompletedTask;
    }

    public Task RemoveFromRoleAsync(Guid userId, string role, CancellationToken cancellationToken)
    {
        Calls++;
        Users[userId].Roles.Remove(role);
        return Task.CompletedTask;
    }

    public Task<bool> RemoveFromRoleUnlessLastAsync(Guid userId, string role, CancellationToken cancellationToken)
    {
        if (!Users[userId].Roles.Contains(role))
        {
            return Task.FromResult(true);
        }

        if (Users.Values.Count(u => u.Roles.Contains(role)) <= 1)
        {
            return Task.FromResult(false);
        }

        Calls++;
        Users[userId].Roles.Remove(role);
        return Task.FromResult(true);
    }

    public Task LockAsync(Guid userId, CancellationToken cancellationToken)
    {
        Calls++;
        Users[userId] = Users[userId] with { Locked = true };
        return Task.CompletedTask;
    }

    public Task UnlockAsync(Guid userId, CancellationToken cancellationToken)
    {
        Calls++;
        Users[userId] = Users[userId] with { Locked = false };
        return Task.CompletedTask;
    }

    private UserSummaryDto Dto(Guid id) => new(id, Users[id].Email, Users[id].Roles.Order().ToList(), Users[id].Locked);
}

/// <summary>
/// Live access as the store sees it: users seeded into <see cref="InMemoryUsers"/> get their stored roles and lock
/// state; any other caller is treated as a valid account whose roles match their claims.
/// </summary>
public sealed class InMemoryUserAccess(InMemoryUsers users, ICurrentUser currentUser) : IUserAccessReader
{
    public Task<UserAccess?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (users.Deleted.Contains(userId))
        {
            return Task.FromResult<UserAccess?>(null);
        }

        if (users.Users.TryGetValue(userId, out var stored))
        {
            return Task.FromResult<UserAccess?>(new UserAccess(stored.Locked, stored.Roles.ToArray()));
        }

        return Task.FromResult<UserAccess?>(userId == currentUser.UserId ? new UserAccess(false, currentUser.Roles) : null);
    }
}

public sealed class InMemoryAudit : IAuditQueryService
{
    public List<AuditEntry> Entries { get; } = [];

    public int Calls { get; private set; }

    public Task<PagedResult<AuditEntry>> QueryAsync(AuditEntryFilter filter, int pageIndex, int pageSize, CancellationToken cancellationToken)
    {
        Calls++;
        var items = Entries.OrderByDescending(e => e.OccurredAtUtc).Skip(pageIndex * pageSize).Take(pageSize).ToList();
        return Task.FromResult(new PagedResult<AuditEntry>(items, Entries.Count, pageIndex, pageSize));
    }

    public Task<AuditEntry?> GetAsync(long id, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Entries.FirstOrDefault(e => e.Id == id) ?? Entries.FirstOrDefault());
    }

    public Task<IReadOnlyList<string>> GetEntityTypesAsync(CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<string>>(Entries.Select(e => e.EntityType).Distinct().ToList());
    }
}

/// <summary>The real Application pipeline over in-memory fakes.</summary>
public sealed class AppHarness
{
    public AppHarness(ICurrentUser user)
    {
        var services = new ServiceCollection();
        services.AddSingleton(user);
        services.AddSingleton<IAppSettingsRepository>(Settings);
        services.AddSingleton<IUserPreferencesRepository>(Preferences);
        services.AddSingleton<IUserAdminService>(Users);
        services.AddSingleton<IUserAccessReader>(new InMemoryUserAccess(Users, user));
        services.AddSingleton<IAuditQueryService>(Audit);
        services.AddSingleton<Portfolios.IPortfolioRepository>(Portfolios);
        services.AddSingleton<Trades.ITradeRepository>(Trades);
        Labels = new InMemoryLabels(Trades);
        services.AddSingleton<Journal.ITradeLabelRepository>(Labels);
        services.AddSingleton<IDateTimeProvider>(Clock);
        services.AddSingleton<IMoneyFieldCatalog>(new ReflectionMoneyFieldCatalog([typeof(AppHarness).Assembly]));
        services.AddApplication();
        Services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }).CreateScope().ServiceProvider;
    }

    public InMemorySettings Settings { get; } = new();

    public InMemoryPreferences Preferences { get; } = new();

    public InMemoryUsers Users { get; } = new();

    public InMemoryAudit Audit { get; } = new();

    public InMemoryPortfolios Portfolios { get; } = new();

    public InMemoryTrades Trades { get; } = new();

    public InMemoryLabels Labels { get; }

    public FakeClock Clock { get; } = new();

    public IServiceProvider Services { get; }

    public Messaging.IDispatcher Dispatcher => Services.GetRequiredService<Messaging.IDispatcher>();
}
