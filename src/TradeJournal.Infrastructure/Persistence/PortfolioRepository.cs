using Microsoft.EntityFrameworkCore;
using Npgsql;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Portfolios;
using TradeJournal.Domain.Portfolios;
using TradeJournal.Infrastructure.Persistence.Configurations;

namespace TradeJournal.Infrastructure.Persistence;

/// <summary>
/// Reads use a short-lived, untracked context. A change runs in one unit of work: a context opened by
/// <see cref="GetForUpdateAsync"/> or <see cref="Add"/> and closed by <see cref="SaveChangesAsync"/>, so a long-lived
/// Blazor circuit never keeps stale tracked entities.
/// </summary>
internal sealed class PortfolioRepository(IDbContextFactory<AppDbContext> contextFactory) : IPortfolioRepository, IAsyncDisposable
{
    private AppDbContext? _unitOfWork;

    public async Task<IReadOnlyList<Portfolio>> ListForOwnerAsync(Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await Owned(context, ownerUserId, includeDeleted)
            .AsNoTracking()
            .OrderBy(p => p.Name)
            .ThenBy(p => p.CreatedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Portfolio?> GetForOwnerAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await Owned(context, ownerUserId, includeDeleted)
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == id, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Portfolio?> GetForUpdateAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken)
    {
        var context = await StartUnitOfWorkAsync(cancellationToken).ConfigureAwait(false);
        return await Owned(context, ownerUserId, includeDeleted)
            .SingleOrDefaultAsync(p => p.Id == id, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<string?> FindActiveNameAsync(Guid ownerUserId, string name, Guid? exceptId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        var lowered = name.Trim().ToLowerInvariant();
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await Owned(context, ownerUserId, includeDeleted: false)
            .AsNoTracking()
            .Where(p => p.Name.ToLower() == lowered && (exceptId == null || p.Id != exceptId))
            .Select(p => p.Name)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public void Add(Portfolio portfolio)
    {
        ArgumentNullException.ThrowIfNull(portfolio);

        // A new unit of work, so nothing left over from an earlier request that never saved is saved with it.
        _unitOfWork?.Dispose();
        _unitOfWork = contextFactory.CreateDbContext();
        _unitOfWork.Portfolios.Add(portfolio);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        var context = _unitOfWork ?? throw new InvalidOperationException("There is nothing to save: no portfolio was loaded for update or added.");
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyException(PortfolioMessages.ChangedElsewhere, ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: PortfolioConfiguration.ActiveNameIndex,
        })
        {
            var name = ex.Entries.Select(e => e.Entity).OfType<Portfolio>().FirstOrDefault()?.Name ?? "that";
            throw new BusinessRuleException(PortfolioMessages.DuplicateName(name), ex);
        }
        finally
        {
            await EndUnitOfWorkAsync().ConfigureAwait(false);
        }
    }

    public ValueTask DisposeAsync() => EndUnitOfWorkAsync();

    /// <summary>The owner's portfolios; the query filter on deleted rows is lifted only here and only on request.</summary>
    private static IQueryable<Portfolio> Owned(AppDbContext context, Guid ownerUserId, bool includeDeleted)
    {
        var query = includeDeleted ? context.Portfolios.IgnoreQueryFilters() : context.Portfolios;
        return query.Where(p => p.OwnerUserId == ownerUserId);
    }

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
