using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Settings;
using TradeJournal.Domain.Settings;

namespace TradeJournal.Infrastructure.Persistence;

internal sealed class AppSettingsRepository(IDbContextFactory<AppDbContext> contextFactory, IDateTimeProvider clock) : IAppSettingsRepository
{
    public async Task<string?> GetValueAsync(string key, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.AppSettings.AsNoTracking()
            .Where(s => s.Key == key)
            .Select(s => s.Value)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SetValueAsync(string key, string value, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var setting = await context.AppSettings.SingleOrDefaultAsync(s => s.Key == key, cancellationToken).ConfigureAwait(false);
        if (setting is null)
        {
            context.AppSettings.Add(new AppSetting(key, value, clock.UtcNow));
        }
        else if (setting.Value != value)
        {
            setting.Update(value, clock.UtcNow);
        }
        else
        {
            return;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
