using Microsoft.EntityFrameworkCore;
using Npgsql;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Domain.Journal;
using TradeJournal.Infrastructure.Persistence.Configurations;

namespace TradeJournal.Infrastructure.Persistence;

/// <summary>
/// Reads use a short-lived, untracked context. A change runs in one unit of work: a context opened by
/// <see cref="GetForUpdateAsync"/> or <see cref="Add"/> and closed by <see cref="SaveChangesAsync"/>. Every read filters by owner.
/// </summary>
internal sealed class TradeLabelRepository(IDbContextFactory<AppDbContext> contextFactory) : ITradeLabelRepository, IAsyncDisposable
{
    private AppDbContext? _unitOfWork;

    public async Task<IReadOnlyList<TradeLabelUsage>> ListForOwnerAsync(Guid ownerUserId, LabelKind? kind, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var labels = context.TradeLabels.AsNoTracking().Where(l => l.OwnerUserId == ownerUserId);
        if (kind is { } k)
        {
            labels = labels.Where(l => l.Kind == k);
        }

        // context.Trades leaves deleted trades out, so the count is of active trades.
        var rows = await labels
            .Select(l => new
            {
                Label = l,
                Count = context.TradeLabelLinks.Count(x => x.LabelId == l.Id && x.OwnerUserId == ownerUserId && context.Trades.Any(t => t.Id == x.TradeId)),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows
            .OrderBy(r => r.Label.Kind)
            .ThenBy(r => r.Label.NormalizedName, StringComparer.Ordinal)
            .Select(r => new TradeLabelUsage(r.Label, r.Count))
            .ToList();
    }

    public async Task<IReadOnlyList<TradeLabel>> GetForOwnerAsync(IReadOnlyCollection<Guid> ids, Guid ownerUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.TradeLabels.AsNoTracking()
            .Where(l => l.OwnerUserId == ownerUserId && ids.Contains(l.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TradeLabel?> FindByNameAsync(Guid ownerUserId, LabelKind kind, string normalizedName, CancellationToken cancellationToken) =>
        (await FindByNamesAsync(ownerUserId, kind, [normalizedName], cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    public async Task<IReadOnlyList<TradeLabel>> FindByNamesAsync(
        Guid ownerUserId, LabelKind kind, IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(normalizedNames);
        if (normalizedNames.Count == 0)
        {
            return [];
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.TradeLabels.AsNoTracking()
            .Where(l => l.OwnerUserId == ownerUserId && l.Kind == kind && normalizedNames.Contains(l.NormalizedName))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TradeLabel?> GetForUpdateAsync(Guid id, Guid ownerUserId, CancellationToken cancellationToken)
    {
        var context = await StartUnitOfWorkAsync(cancellationToken).ConfigureAwait(false);
        return await context.TradeLabels
            .SingleOrDefaultAsync(l => l.Id == id && l.OwnerUserId == ownerUserId, cancellationToken)
            .ConfigureAwait(false);
    }

    public void Add(TradeLabel label)
    {
        ArgumentNullException.ThrowIfNull(label);

        // A new unit of work, so nothing left over from an earlier request that never saved is saved with it.
        _unitOfWork?.Dispose();
        _unitOfWork = contextFactory.CreateDbContext();
        _unitOfWork.TradeLabels.Add(label);
    }

    public async Task RemoveAsync(TradeLabel label, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(label);
        var context = _unitOfWork ?? throw new InvalidOperationException("Load the label for update before removing it.");

        // Links on deleted trades go too, so the label can be removed. Each is tracked, so each is audited as a Delete.
        var links = await context.TradeLabelLinks
            .Where(l => l.LabelId == label.Id && l.OwnerUserId == label.OwnerUserId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        context.TradeLabelLinks.RemoveRange(links);
        context.TradeLabels.Remove(label);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        var context = _unitOfWork ?? throw new InvalidOperationException("There is nothing to save: no label was loaded for update or added.");
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: TradeLabelConfiguration.UniqueNameIndex,
        })
        {
            var label = ex.Entries.Select(e => e.Entity).OfType<TradeLabel>().FirstOrDefault();
            throw new BusinessRuleException(
                label is null ? JournalMessages.LabelAddedElsewhere : JournalMessages.NameTaken(label.Kind, label.Name), ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            // A trade picked up the label between loading its links and deleting it.
            throw new ConcurrencyException(JournalMessages.LabelAddedElsewhere, ex);
        }
        finally
        {
            await EndUnitOfWorkAsync().ConfigureAwait(false);
        }
    }

    public ValueTask DisposeAsync() => EndUnitOfWorkAsync();

    private async Task<AppDbContext> StartUnitOfWorkAsync(CancellationToken cancellationToken)
    {
        await EndUnitOfWorkAsync().ConfigureAwait(false);
        _unitOfWork = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return _unitOfWork;
    }

    private async ValueTask EndUnitOfWorkAsync()
    {
        if (_unitOfWork is { } context)
        {
            _unitOfWork = null;
            await context.DisposeAsync().ConfigureAwait(false);
        }
    }
}
