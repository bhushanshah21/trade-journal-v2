using Microsoft.EntityFrameworkCore;
using Npgsql;
using TradeJournal.Application.Preferences;
using TradeJournal.Domain.Users;

namespace TradeJournal.Infrastructure.Persistence;

internal sealed class UserPreferencesRepository(IDbContextFactory<AppDbContext> contextFactory) : IUserPreferencesRepository
{
    public async Task<bool> GetHideDollarAmountsAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.UserPreferences.AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => p.HideDollarAmounts)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, bool>> GetHideDollarAmountsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var ids = userIds.Distinct().ToArray();
        var stored = await context.UserPreferences.AsNoTracking()
            .Where(p => ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.HideDollarAmounts, cancellationToken)
            .ConfigureAwait(false);
        return ids.ToDictionary(id => id, id => stored.TryGetValue(id, out var hide) && hide);
    }

    public async Task SetHideDollarAmountsAsync(Guid userId, bool hide, CancellationToken cancellationToken)
    {
        try
        {
            await TrySetHideDollarAmountsAsync(userId, hide, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another save created this user's row first (two tabs, or a double click). The row exists now,
            // so this attempt becomes an ordinary update in a fresh context.
            await TrySetHideDollarAmountsAsync(userId, hide, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task TrySetHideDollarAmountsAsync(Guid userId, bool hide, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var preferences = await context.UserPreferences.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken).ConfigureAwait(false);
        if (preferences is null)
        {
            preferences = new UserPreferences(userId);
            preferences.SetHideDollarAmounts(hide);
            context.UserPreferences.Add(preferences);
        }
        else if (preferences.HideDollarAmounts != hide)
        {
            preferences.SetHideDollarAmounts(hide);
        }
        else
        {
            return;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
