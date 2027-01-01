using Microsoft.EntityFrameworkCore;
using Npgsql;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Infrastructure.Persistence.Configurations;

namespace TradeJournal.Infrastructure.Persistence;

/// <summary>
/// Reads use a short-lived, untracked context. A change runs in one unit of work: a context opened by
/// <see cref="GetForUpdateAsync"/> or <see cref="Add"/> and closed by <see cref="SaveChangesAsync"/>, so a long-lived
/// Blazor circuit never keeps stale tracked entities. Every read filters by owner.
/// </summary>
internal sealed class TradeRepository(IDbContextFactory<AppDbContext> contextFactory, TimeProvider? timeProvider = null) : ITradeRepository, IAsyncDisposable
{
    private AppDbContext? _unitOfWork;

    public async Task<PagedResult<Trade>> ListForOwnerAsync(
        Guid ownerUserId, JournalFilter filter, int pageIndex, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var query = await FilteredAsync(context, ownerUserId, filter, (timeProvider ?? TimeProvider.System).GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (query is null)
        {
            return new PagedResult<Trade>([], 0, pageIndex, pageSize);
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await WithChildren(Sorted(query, filter.Sort).Skip(pageIndex * pageSize).Take(pageSize))
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<Trade>(items, total, pageIndex, pageSize);
    }

    public async Task<IReadOnlyList<Trade>> ListForJournalAsync(Guid ownerUserId, JournalFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var query = await FilteredAsync(context, ownerUserId, filter, (timeProvider ?? TimeProvider.System).GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (query is null)
        {
            return [];
        }

        return await WithChildren(Sorted(query, filter.Sort))
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> SetupsForOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var used = await context.Trades
            .Where(t => t.OwnerUserId == ownerUserId && t.Setup != null)
            .GroupBy(t => t.Setup!)
            .Select(g => new { Setup = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return SetupSuggestions.From(used.Select(u => (u.Setup, u.Count)));
    }

    public async Task<Trade?> GetForOwnerAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await WithChildren(Owned(context, ownerUserId, includeDeleted))
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == id, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Trade?> GetForUpdateAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken)
    {
        var context = await StartUnitOfWorkAsync(cancellationToken).ConfigureAwait(false);
        return await WithChildren(Owned(context, ownerUserId, includeDeleted))
            .SingleOrDefaultAsync(t => t.Id == id, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Guid?> LastUsedPortfolioIdAsync(Guid ownerUserId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Trades
            .Where(t => t.OwnerUserId == ownerUserId && !t.IsDeleted)
            .OrderByDescending(t => t.CreatedAtUtc)
            .Select(t => (Guid?)t.PortfolioId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> PortfolioHasTradesAsync(Guid portfolioId, bool includeDeleted, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var trades = includeDeleted ? context.Trades.IgnoreQueryFilters() : context.Trades;
        return await trades.AnyAsync(t => t.PortfolioId == portfolioId, cancellationToken).ConfigureAwait(false);
    }

    public void Add(Trade trade)
    {
        ArgumentNullException.ThrowIfNull(trade);

        // A new unit of work, so nothing left over from an earlier request that never saved is saved with it.
        _unitOfWork?.Dispose();
        _unitOfWork = contextFactory.CreateDbContext();
        _unitOfWork.Trades.Add(trade);
    }

    public void AddLabels(IEnumerable<TradeLabel> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        var context = _unitOfWork ?? throw new InvalidOperationException("Load or add a trade before adding its new labels.");
        context.TradeLabels.AddRange(labels);
    }

    public void AddScreenshotContent(TradeScreenshotContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var context = _unitOfWork ?? throw new InvalidOperationException("Load a trade for update before adding a screenshot.");
        context.TradeScreenshotContents.Add(content);
    }

    public async Task<TradeScreenshotContent?> GetScreenshotContentAsync(Guid screenshotId, Guid ownerUserId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.TradeScreenshotContents
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.ScreenshotId == screenshotId && c.OwnerUserId == ownerUserId, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        var context = _unitOfWork ?? throw new InvalidOperationException("There is nothing to save: no trade was loaded for update or added.");
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyException(TradeMessages.ChangedElsewhere, ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: TradeLabelConfiguration.UniqueNameIndex or TradeLabelLinkConfiguration.UniqueLinkIndex,
        })
        {
            // Another tab created the same tag or linked it first.
            throw new ConcurrencyException(JournalMessages.LabelAddedElsewhere, ex);
        }
        finally
        {
            await EndUnitOfWorkAsync().ConfigureAwait(false);
        }
    }

    public ValueTask DisposeAsync() => EndUnitOfWorkAsync();

    /// <summary>The owner's trades; the query filter on deleted rows is lifted only here and only on request.</summary>
    private static IQueryable<Trade> Owned(AppDbContext context, Guid ownerUserId, bool includeDeleted)
    {
        var query = includeDeleted ? context.Trades.IgnoreQueryFilters() : context.Trades;
        return query.Where(t => t.OwnerUserId == ownerUserId);
    }

    /// <summary>
    /// The owner's trades matching the stored part of the filter, or null when a tag or mistake id in it isn't one of the
    /// owner's labels of that kind (so it matches nothing).
    /// </summary>
    private static async Task<IQueryable<Trade>?> FilteredAsync(AppDbContext context, Guid ownerUserId, JournalFilter filter, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var tags = filter.Tags.Distinct().ToList();
        var mistakes = filter.Mistakes.Distinct().ToList();
        if (tags.Count + mistakes.Count > 0)
        {
            var ids = tags.Concat(mistakes).ToList();
            var owned = await context.TradeLabels
                .Where(l => l.OwnerUserId == ownerUserId && ids.Contains(l.Id))
                .Select(l => new { l.Id, l.Kind })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var known = owned.Select(l => (l.Id, l.Kind)).ToHashSet();
            if (tags.Any(id => !known.Contains((id, LabelKind.Tag))) || mistakes.Any(id => !known.Contains((id, LabelKind.Mistake))))
            {
                return null;
            }
        }

        var query = Owned(context, ownerUserId, filter.IncludeDeleted);
        if (filter.PortfolioId is { } portfolioId)
        {
            query = query.Where(t => t.PortfolioId == portfolioId);
        }

        if (filter.Instrument is { } instrument)
        {
            query = query.Where(t => t.Instrument == instrument);
        }

        if (filter.Status is { } status)
        {
            query = query.Where(t => t.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(filter.Symbol))
        {
            var symbol = Symbol.Normalize(filter.Symbol);
            query = query.Where(t => t.Symbol.StartsWith(symbol));
        }

        if (filter.Direction is { } direction)
        {
            query = query.Where(t => t.Direction == direction);
        }

        if (filter.Style is { } style)
        {
            // Matches the style the list shows (TradeStyleRule.Effective): an open trade the user never styled that was
            // opened before today in New York shows as Swing.
            var startOfToday = TradeStyleRule.StartOfMarketDayUtc(nowUtc);
            query = style == TradeStyle.Swing
                ? query.Where(t => t.Style == TradeStyle.Swing
                    || (!t.StyleSetByUser && t.ClosedAtUtc == null && t.OpenedAtUtc != null && t.OpenedAtUtc < startOfToday))
                : query.Where(t => t.Style == style
                    && !(!t.StyleSetByUser && t.ClosedAtUtc == null && t.OpenedAtUtc != null && t.OpenedAtUtc < startOfToday));
        }

        if (filter.SetupKey is { } setup)
        {
            // Setups are stored trimmed; upper(setup) uses ix_trades_owner_user_id_upper_setup.
            query = query.Where(t => t.Setup != null && t.Setup.ToUpper() == setup);
        }

        foreach (var labelId in tags.Concat(mistakes))
        {
            query = query.Where(t => t.LabelLinks.Any(l => l.LabelId == labelId));
        }

        if (filter.Rating is { } rating)
        {
            query = query.Where(t => t.Rating == rating);
        }

        if (filter.DateBasis == JournalDateBasis.Closed)
        {
            if (filter.FromUtc is { } from)
            {
                query = query.Where(t => t.ClosedAtUtc != null && t.ClosedAtUtc >= from);
            }

            if (filter.ToUtc is { } to)
            {
                query = query.Where(t => t.ClosedAtUtc != null && t.ClosedAtUtc <= to);
            }
        }
        else
        {
            if (filter.FromUtc is { } from)
            {
                query = query.Where(t => (t.OpenedAtUtc ?? t.CreatedAtUtc) >= from);
            }

            if (filter.ToUtc is { } to)
            {
                query = query.Where(t => (t.OpenedAtUtc ?? t.CreatedAtUtc) <= to);
            }
        }

        return query;
    }

    /// <summary>The stored sorts; the P&amp;L % and R sorts fall back to newest opened first until they are calculated.</summary>
    private static IQueryable<Trade> Sorted(IQueryable<Trade> query, JournalSort sort) => sort switch
    {
        JournalSort.OpenedAsc => query.OrderBy(t => t.OpenedAtUtc ?? t.CreatedAtUtc).ThenBy(t => t.Id),
        JournalSort.ClosedDesc => query.OrderBy(t => t.ClosedAtUtc == null).ThenByDescending(t => t.ClosedAtUtc).ThenByDescending(t => t.Id),
        JournalSort.ClosedAsc => query.OrderBy(t => t.ClosedAtUtc == null).ThenBy(t => t.ClosedAtUtc).ThenBy(t => t.Id),
        _ => query.OrderByDescending(t => t.OpenedAtUtc ?? t.CreatedAtUtc).ThenByDescending(t => t.Id),
    };

    /// <summary>The trade with every child it loads with: never the screenshot bytes, which only <see cref="GetScreenshotContentAsync"/> reads.</summary>
    private static IQueryable<Trade> WithChildren(IQueryable<Trade> query) =>
        query.Include(t => t.Fills)
            .Include(t => t.Stops)
            .Include(t => t.Targets)
            .Include(t => t.LabelLinks)
            .Include(t => t.Screenshots)
            .AsSplitQuery();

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
