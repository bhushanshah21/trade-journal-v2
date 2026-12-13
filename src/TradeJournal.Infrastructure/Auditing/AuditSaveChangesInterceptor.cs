using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using TradeJournal.Application.Abstractions;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;
using TradeJournal.Domain.Settings;
using TradeJournal.Infrastructure.Identity;

namespace TradeJournal.Infrastructure.Auditing;

/// <summary>
/// Writes an append-only <see cref="AuditEntry"/> for every create, update and delete of an
/// <see cref="IAuditable"/> entity, an Identity user, or a user-role link, in the same transaction
/// as the change. Secrets and <see cref="AuditIgnoreAttribute"/> properties never reach the JSON.
/// </summary>
public sealed class AuditSaveChangesInterceptor(ICurrentUser currentUser, IDateTimeProvider clock) : SaveChangesInterceptor
{
    /// <summary>Identity columns that must never be written to audit JSON.</summary>
    public static readonly IReadOnlySet<string> SecretProperties = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(IdentityUser.PasswordHash),
        nameof(IdentityUser.SecurityStamp),
        nameof(IdentityUser.ConcurrencyStamp),
    };

    internal const string UserEntityType = "User";
    internal const string UserRoleEntityType = "UserRole";

    // Enums are written by name (for example "Long", "Buy") so audit rows read the same as the database.
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false, Converters = { new JsonStringEnumConverter() } };

    private readonly ConditionalWeakTable<DbContext, SaveState> _states = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is { } context)
        {
            BeforeSaveAsync(context, sync: true, CancellationToken.None).GetAwaiter().GetResult();
        }

        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is { } context)
        {
            await BeforeSaveAsync(context, sync: false, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is { } context)
        {
            AfterSaveAsync(context, sync: true, CancellationToken.None).GetAwaiter().GetResult();
        }

        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is { } context)
        {
            await AfterSaveAsync(context, sync: false, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is { } context)
        {
            FailAsync(context, sync: true).GetAwaiter().GetResult();
        }
    }

    public override async Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is { } context)
        {
            await FailAsync(context, sync: false).ConfigureAwait(false);
        }
    }

    private async Task BeforeSaveAsync(DbContext context, bool sync, CancellationToken cancellationToken)
    {
        var state = _states.GetOrCreateValue(context);
        if (state.WritingDeferred)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();

        foreach (var entry in context.ChangeTracker.Entries<AuditEntry>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException("Audit rows are append-only; they can't be updated or deleted.");
            }
        }

        var candidates = context.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && IsAudited(e))
            .ToList();

        foreach (var entry in candidates)
        {
            if (entry.State == EntityState.Added && entry.Properties.Any(p => p.Metadata.IsPrimaryKey() && p.IsTemporary))
            {
                // Database-generated key: write the row after the save, inside the same transaction.
                state.Deferred.Add(entry);
                continue;
            }

            var audit = await BuildAsync(context, entry, entry.State, sync, cancellationToken).ConfigureAwait(false);
            if (audit is not null)
            {
                context.Set<AuditEntry>().Add(audit);
            }
        }

        if (state.Deferred.Count > 0 && context.Database.CurrentTransaction is null)
        {
            state.OwnedTransaction = sync
                ? context.Database.BeginTransaction()
                : await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task AfterSaveAsync(DbContext context, bool sync, CancellationToken cancellationToken)
    {
        if (!_states.TryGetValue(context, out var state) || state.WritingDeferred)
        {
            return;
        }

        try
        {
            if (state.Deferred.Count > 0)
            {
                foreach (var entry in state.Deferred)
                {
                    var audit = await BuildAsync(context, entry, EntityState.Added, sync, cancellationToken).ConfigureAwait(false);
                    if (audit is not null)
                    {
                        context.Set<AuditEntry>().Add(audit);
                    }
                }

                state.Deferred.Clear();
                state.WritingDeferred = true;
                if (sync)
                {
                    context.SaveChanges();
                }
                else
                {
                    await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
            }

            if (state.OwnedTransaction is { } tx)
            {
                if (sync)
                {
                    tx.Commit();
                }
                else
                {
                    await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch
        {
            state.WritingDeferred = false;
            await FailAsync(context, sync).ConfigureAwait(false);
            throw;
        }
        finally
        {
            await ResetAsync(context, state, sync).ConfigureAwait(false);
        }
    }

    private async Task FailAsync(DbContext context, bool sync)
    {
        if (!_states.TryGetValue(context, out var state) || state.WritingDeferred)
        {
            return;
        }

        if (state.OwnedTransaction is { } tx)
        {
            if (sync)
            {
                tx.Rollback();
            }
            else
            {
                await tx.RollbackAsync().ConfigureAwait(false);
            }
        }

        await ResetAsync(context, state, sync).ConfigureAwait(false);
    }

    private async Task ResetAsync(DbContext context, SaveState state, bool sync)
    {
        if (state.OwnedTransaction is { } tx)
        {
            if (sync)
            {
                tx.Dispose();
            }
            else
            {
                await tx.DisposeAsync().ConfigureAwait(false);
            }
        }

        state.OwnedTransaction = null;
        state.Deferred.Clear();
        state.WritingDeferred = false;
        _states.Remove(context);
    }

    private static bool IsAudited(EntityEntry entry) =>
        entry.Entity is IAuditable or AppUser or IdentityUserRole<Guid>;

    private async Task<AuditEntry?> BuildAsync(DbContext context, EntityEntry entry, EntityState state, bool sync, CancellationToken cancellationToken)
    {
        var excluded = ExcludedProperties(entry);
        string? before = null;
        string? after = null;

        switch (state)
        {
            case EntityState.Added:
                after = Serialize(Values(entry, excluded, current: true, onlyChanged: false));
                break;

            case EntityState.Deleted:
                before = Serialize(Values(entry, excluded, current: false, onlyChanged: false));
                break;

            case EntityState.Modified:
                var changedBefore = Values(entry, excluded, current: false, onlyChanged: true);
                var changedAfter = Values(entry, excluded, current: true, onlyChanged: true);
                var passwordChanged = entry.Entity is AppUser && HasChanged(entry.Property(nameof(AppUser.PasswordHash)));
                if (passwordChanged)
                {
                    changedAfter["PasswordChanged"] = true;
                }

                if (!passwordChanged && !changedAfter.Keys.Except(KeyNames(entry)).Any())
                {
                    // Only secrets or nothing changed: nothing worth recording.
                    return null;
                }

                before = Serialize(changedBefore);
                after = Serialize(changedAfter);
                break;

            default:
                return null;
        }

        var (entityType, action, ownerUserId, extra) = await DescribeAsync(context, entry, state, sync, cancellationToken).ConfigureAwait(false);
        if (extra is not null)
        {
            after = Serialize(Merge(after, extra));
        }

        var (actorId, actorName) = Actor(entry, state);

        return AuditEntry.Create(
            clock.UtcNow,
            action,
            entityType,
            KeyString(entry),
            actorId,
            actorName,
            before,
            after,
            ownerUserId,
            currentUser.CorrelationId,
            currentUser.IpAddress);
    }

    /// <summary>
    /// The signed-in user or the system. With no signed-in user, only self-registration (the new account and
    /// its first role link) is attributed to the account being created. Any other anonymous change, such as the
    /// failed-sign-in counter bumped by whoever typed a wrong password, has no actor; the account is still
    /// recorded as the entity and the owner, with the IP and correlation id.
    /// </summary>
    private (Guid? Id, string? Name) Actor(EntityEntry entry, EntityState state)
    {
        if (currentUser.UserId is not null || currentUser.UserName is not null)
        {
            return (currentUser.UserId, currentUser.UserName);
        }

        if (state != EntityState.Added)
        {
            return (null, null);
        }

        return entry.Entity switch
        {
            AppUser user => (user.Id, user.Email ?? user.UserName),
            IdentityUserRole<Guid> link => (link.UserId, entry.Context.Set<AppUser>().Local.FirstOrDefault(u => u.Id == link.UserId)?.Email),
            _ => (null, null),
        };
    }

    private static async Task<(string EntityType, AuditAction Action, Guid? Owner, Dictionary<string, object?>? Extra)> DescribeAsync(
        DbContext context, EntityEntry entry, EntityState state, bool sync, CancellationToken cancellationToken)
    {
        switch (entry.Entity)
        {
            case AppUser appUser:
                return (UserEntityType, CrudAction(state), appUser.Id, null);

            case IdentityUserRole<Guid> link:
                var role = sync
                    ? context.Set<IdentityRole<Guid>>().Find(link.RoleId)
                    : await context.Set<IdentityRole<Guid>>().FindAsync([link.RoleId], cancellationToken).ConfigureAwait(false);
                var user = sync
                    ? context.Set<AppUser>().Find(link.UserId)
                    : await context.Set<AppUser>().FindAsync([link.UserId], cancellationToken).ConfigureAwait(false);
                var extra = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["Role"] = role?.Name,
                    ["UserEmail"] = user?.Email,
                };
                var action = state == EntityState.Deleted ? AuditAction.RoleRemoved : AuditAction.RoleAdded;
                return (UserRoleEntityType, action, link.UserId, extra);

            case AppSetting:
                return (nameof(AppSetting), state == EntityState.Deleted ? AuditAction.Delete : AuditAction.SettingChanged, null, null);

            default:
                var owner = entry.Entity is IOwnedByUser owned ? owned.OwnerUserId : (Guid?)null;
                return (entry.Metadata.ClrType.Name, SoftDeleteAction(entry, state) ?? CrudAction(state), owner, null);
        }
    }

    /// <summary>
    /// For an <see cref="ISoftDeletable"/> update that flips <see cref="ISoftDeletable.IsDeleted"/>: false to true is a
    /// Delete, true to false a Restore. Anything else is not a soft-delete action.
    /// </summary>
    private static AuditAction? SoftDeleteAction(EntityEntry entry, EntityState state)
    {
        if (state != EntityState.Modified || entry.Entity is not ISoftDeletable)
        {
            return null;
        }

        var isDeleted = entry.Property(nameof(ISoftDeletable.IsDeleted));
        if (!HasChanged(isDeleted))
        {
            return null;
        }

        return isDeleted.CurrentValue is true ? AuditAction.Delete : AuditAction.Restore;
    }

    private static AuditAction CrudAction(EntityState state) => state switch
    {
        EntityState.Added => AuditAction.Create,
        EntityState.Deleted => AuditAction.Delete,
        _ => AuditAction.Update,
    };

    private static HashSet<string> ExcludedProperties(EntityEntry entry)
    {
        var excluded = new HashSet<string>(SecretProperties, StringComparer.Ordinal);
        excluded.UnionWith(AuditAttributes.GetAuditIgnoredProperties(entry.Metadata.ClrType));
        return excluded;
    }

    private static IEnumerable<string> KeyNames(EntityEntry entry) =>
        entry.Metadata.FindPrimaryKey()?.Properties.Select(p => p.Name) ?? [];

    private static Dictionary<string, object?> Values(EntityEntry entry, HashSet<string> excluded, bool current, bool onlyChanged)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            if (excluded.Contains(name))
            {
                continue;
            }

            if (onlyChanged && !property.Metadata.IsPrimaryKey() && !HasChanged(property))
            {
                continue;
            }

            values[name] = current ? property.CurrentValue : property.OriginalValue;
        }

        return values;
    }

    private static bool HasChanged(PropertyEntry property) =>
        property.IsModified && !Equals(property.OriginalValue, property.CurrentValue);

    private static string? KeyString(EntityEntry entry)
    {
        var key = entry.Metadata.FindPrimaryKey();
        if (key is null)
        {
            return null;
        }

        // A user-role link is recorded against the user it changes.
        if (entry.Entity is IdentityUserRole<Guid> link)
        {
            return link.UserId.ToString();
        }

        return string.Join("|", key.Properties.Select(p => Convert.ToString(entry.Property(p.Name).CurrentValue, System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static Dictionary<string, object?> Merge(string? json, Dictionary<string, object?> extra)
    {
        var merged = json is null
            ? new Dictionary<string, object?>(StringComparer.Ordinal)
            : JsonSerializer.Deserialize<Dictionary<string, object?>>(json, JsonOptions) ?? new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (k, v) in extra)
        {
            merged[k] = v;
        }

        return merged;
    }

    private static string Serialize(Dictionary<string, object?> values) => JsonSerializer.Serialize(values, JsonOptions);

    private sealed class SaveState
    {
        public List<EntityEntry> Deferred { get; } = [];

        public IDbContextTransaction? OwnedTransaction { get; set; }

        public bool WritingDeferred { get; set; }
    }
}
