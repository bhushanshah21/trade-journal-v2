using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Users;
using TradeJournal.Infrastructure.Persistence;
using TradeJournal.Infrastructure.Services;

namespace TradeJournal.Infrastructure.Identity;

/// <summary>
/// User administration over Identity. Each operation runs in a fresh DI scope (so a Blazor circuit
/// never holds a long-lived DbContext) with the caller copied in as the audit actor.
/// </summary>
internal sealed class UserAdminService(IServiceScopeFactory scopeFactory, ICurrentUser currentUser, TimeProvider timeProvider) : IUserAdminService
{
    public Task<IReadOnlyList<UserSummaryDto>> ListUsersAsync(CancellationToken cancellationToken) =>
        RunAsync<IReadOnlyList<UserSummaryDto>>(async users =>
        {
            var all = await users.Users.AsNoTracking().OrderBy(u => u.Email).ToListAsync(cancellationToken).ConfigureAwait(false);
            var result = new List<UserSummaryDto>(all.Count);
            foreach (var user in all)
            {
                result.Add(await ToDtoAsync(users, user).ConfigureAwait(false));
            }

            return result;
        });

    public Task<UserSummaryDto?> FindUserAsync(Guid userId, CancellationToken cancellationToken) =>
        RunAsync(async users =>
        {
            var user = await users.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
            return user is null ? null : await ToDtoAsync(users, user).ConfigureAwait(false);
        });

    public Task<int> CountUsersInRoleAsync(string role, CancellationToken cancellationToken) =>
        RunAsync(async users => (await users.GetUsersInRoleAsync(role).ConfigureAwait(false)).Count);

    // Role changes don't rotate the security stamp: that would sign the user out everywhere. Instead the cookie
    // re-reads roles from the database on every request (SecurityStampValidatorOptions.ValidationInterval is zero
    // in the web host), and the Application pipeline checks roles against the database for every request.
    public Task AddToRoleAsync(Guid userId, string role, CancellationToken cancellationToken) =>
        RunAsync(async users =>
        {
            var user = await RequireAsync(users, userId).ConfigureAwait(false);
            Check(await users.AddToRoleAsync(user, role).ConfigureAwait(false));
            return true;
        });

    public Task RemoveFromRoleAsync(Guid userId, string role, CancellationToken cancellationToken) =>
        RunAsync(async users =>
        {
            var user = await RequireAsync(users, userId).ConfigureAwait(false);
            Check(await users.RemoveFromRoleAsync(user, role).ConfigureAwait(false));
            return true;
        });

    public Task<bool> RemoveFromRoleUnlessLastAsync(Guid userId, string role, CancellationToken cancellationToken) =>
        RunAsync(async (users, services) =>
        {
            var context = services.GetRequiredService<AppDbContext>();
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            // Lock the role row first: concurrent removals from the same role queue here, and each one counts
            // the members only after the previous one has committed.
            var normalized = users.NormalizeName(role) ?? role;
            await context.Database
                .ExecuteSqlInterpolatedAsync($"SELECT 1 FROM roles WHERE normalized_name = {normalized} FOR UPDATE", cancellationToken)
                .ConfigureAwait(false);

            var user = await RequireAsync(users, userId).ConfigureAwait(false);
            if (!await users.IsInRoleAsync(user, role).ConfigureAwait(false))
            {
                return true;
            }

            var members = await users.GetUsersInRoleAsync(role).ConfigureAwait(false);
            if (members.Count <= 1)
            {
                return false;
            }

            Check(await users.RemoveFromRoleAsync(user, role).ConfigureAwait(false));
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return true;
        });

    public Task LockAsync(Guid userId, CancellationToken cancellationToken) =>
        RunAsync(async users =>
        {
            var user = await RequireAsync(users, userId).ConfigureAwait(false);
            Check(await users.SetLockoutEnabledAsync(user, true).ConfigureAwait(false));
            Check(await users.SetLockoutEndDateAsync(user, AdminLock.Until).ConfigureAwait(false));
            Check(await users.UpdateSecurityStampAsync(user).ConfigureAwait(false));
            return true;
        });

    public Task UnlockAsync(Guid userId, CancellationToken cancellationToken) =>
        RunAsync(async users =>
        {
            var user = await RequireAsync(users, userId).ConfigureAwait(false);
            Check(await users.SetLockoutEndDateAsync(user, null).ConfigureAwait(false));
            Check(await users.ResetAccessFailedCountAsync(user).ConfigureAwait(false));
            return true;
        });

    private Task<T> RunAsync<T>(Func<UserManager<AppUser>, Task<T>> action) => RunAsync((users, _) => action(users));

    private async Task<T> RunAsync<T>(Func<UserManager<AppUser>, IServiceProvider, Task<T>> action)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentUserContext>().CopyFrom(currentUser);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        return await action(users, scope.ServiceProvider).ConfigureAwait(false);
    }

    private async Task<UserSummaryDto> ToDtoAsync(UserManager<AppUser> users, AppUser user)
    {
        var roles = await users.GetRolesAsync(user).ConfigureAwait(false);
        var locked = user.LockoutEnabled && user.LockoutEnd is { } end && end > timeProvider.GetUtcNow();
        return new UserSummaryDto(user.Id, user.Email ?? user.UserName ?? string.Empty, roles.Order(StringComparer.Ordinal).ToArray(), locked);
    }

    private static async Task<AppUser> RequireAsync(UserManager<AppUser> users, Guid userId) =>
        await users.FindByIdAsync(userId.ToString()).ConfigureAwait(false) ?? throw new NotFoundException("User not found.");

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new BusinessRuleException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }
}
