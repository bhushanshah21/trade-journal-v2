using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Abstractions;
using TradeJournal.Infrastructure.Persistence;

namespace TradeJournal.Infrastructure.Identity;

/// <summary>Reads a user's live roles and admin-lock state with one short-lived context per call.</summary>
internal sealed class UserAccessReader(IDbContextFactory<AppDbContext> contextFactory) : IUserAccessReader
{
    public async Task<UserAccess?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var user = await context.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.LockoutEnabled, u.LockoutEnd })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (user is null)
        {
            return null;
        }

        var roles = await (
                from link in context.Set<IdentityUserRole<Guid>>().AsNoTracking()
                join role in context.Roles.AsNoTracking() on link.RoleId equals role.Id
                where link.UserId == userId
                select role.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Only an admin lock counts. The automatic lockout after wrong passwords guards the sign-in form, not live sessions.
        var lockedOut = AdminLock.IsActive(user.LockoutEnabled, user.LockoutEnd);
        return new UserAccess(lockedOut, roles.OfType<string>().ToArray());
    }
}
