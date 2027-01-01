using TradeJournal.Application.Auditing;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests.Support;

/// <summary>In-memory trades. Saving bumps every version, like PostgreSQL's xmin.</summary>
public sealed class InMemoryTrades : ITradeRepository
{
    private readonly List<TradeLabel> _pendingLabels = [];
    private readonly List<TradeScreenshotContent> _pendingContents = [];

    public List<Trade> Items { get; } = [];

    /// <summary>Saved labels; shared with the in-memory label repository.</summary>
    public List<TradeLabel> Labels { get; } = [];

    /// <summary>Saved screenshot bytes.</summary>
    public List<TradeScreenshotContent> Contents { get; } = [];

    public int Saves { get; private set; }

    public Task<PagedResult<Trade>> ListForOwnerAsync(Guid ownerUserId, JournalFilter filter, int pageIndex, int pageSize, CancellationToken cancellationToken)
    {
        var all = Filtered(ownerUserId, filter);
        return Task.FromResult(new PagedResult<Trade>(all.Skip(pageIndex * pageSize).Take(pageSize).ToList(), all.Count, pageIndex, pageSize));
    }

    public Task<IReadOnlyList<Trade>> ListForJournalAsync(Guid ownerUserId, JournalFilter filter, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Trade>>(Filtered(ownerUserId, filter));

    public Task<IReadOnlyList<string>> SetupsForOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken) =>
        Task.FromResult(SetupSuggestions.From(Owned(ownerUserId, false)
            .Where(t => t.Setup is not null)
            .GroupBy(t => t.Setup!, StringComparer.Ordinal)
            .Select(g => (g.Key, g.Count()))));

    public Task<Trade?> GetForOwnerAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken) =>
        Task.FromResult(Owned(ownerUserId, includeDeleted).SingleOrDefault(t => t.Id == id));

    public Task<Trade?> GetForUpdateAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken) =>
        GetForOwnerAsync(id, ownerUserId, includeDeleted, cancellationToken);

    public Task<Guid?> LastUsedPortfolioIdAsync(Guid ownerUserId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Where(t => t.OwnerUserId == ownerUserId && !t.IsDeleted).OrderByDescending(t => t.CreatedAtUtc).Select(t => (Guid?)t.PortfolioId).FirstOrDefault());

    public Task<bool> PortfolioHasTradesAsync(Guid portfolioId, bool includeDeleted, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Any(t => t.PortfolioId == portfolioId && (includeDeleted || !t.IsDeleted)));

    public void Add(Trade trade) => Items.Add(trade);

    public void AddLabels(IEnumerable<TradeLabel> labels) => _pendingLabels.AddRange(labels);

    public void AddScreenshotContent(TradeScreenshotContent content) => _pendingContents.Add(content);

    public Task<TradeScreenshotContent?> GetScreenshotContentAsync(Guid screenshotId, Guid ownerUserId, CancellationToken cancellationToken) =>
        Task.FromResult(Contents.SingleOrDefault(c => c.ScreenshotId == screenshotId && c.OwnerUserId == ownerUserId));

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Saves++;
        Labels.AddRange(_pendingLabels);
        Contents.AddRange(_pendingContents);
        _pendingLabels.Clear();
        _pendingContents.Clear();

        // Like ON DELETE CASCADE: bytes go with their screenshot.
        var live = Items.SelectMany(t => t.Screenshots).Select(s => s.Id).ToHashSet();
        Contents.RemoveAll(c => !live.Contains(c.ScreenshotId));
        foreach (var t in Items)
        {
            SetVersion(t, t.Version + 1);
        }

        return Task.CompletedTask;
    }

    /// <summary>Adds a stored trade.</summary>
    public Trade Seed(Trade trade)
    {
        SetVersion(trade, 1);
        Items.Add(trade);
        return trade;
    }

    private static void SetVersion(Trade t, uint version) =>
        typeof(Trade).GetProperty(nameof(Trade.Version))!.SetValue(t, version);

    /// <summary>The stored part of the filter, as the real repository applies it in SQL.</summary>
    private List<Trade> Filtered(Guid ownerUserId, JournalFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        bool Owns(Guid id, LabelKind kind) => Labels.Any(l => l.Id == id && l.OwnerUserId == ownerUserId && l.Kind == kind);
        if (!filter.Tags.All(id => Owns(id, LabelKind.Tag)) || !filter.Mistakes.All(id => Owns(id, LabelKind.Mistake)))
        {
            return [];
        }

        var symbol = string.IsNullOrWhiteSpace(filter.Symbol) ? null : Symbol.Normalize(filter.Symbol);
        var setup = filter.SetupKey;
        var closed = filter.DateBasis == JournalDateBasis.Closed;
        var query = Owned(ownerUserId, filter.IncludeDeleted).Where(t =>
            (filter.PortfolioId is null || t.PortfolioId == filter.PortfolioId)
            && (filter.Instrument is null || t.Instrument == filter.Instrument)
            && (filter.Status is null || t.Status == filter.Status)
            && (symbol is null || t.Symbol.StartsWith(symbol, StringComparison.Ordinal))
            && (filter.Direction is null || t.Direction == filter.Direction)
            && (filter.Style is null || t.Style == filter.Style)
            && (setup is null || (t.Setup is not null && t.Setup.ToUpperInvariant() == setup))
            && filter.Tags.Concat(filter.Mistakes).All(id => t.LabelIds.Contains(id))
            && (filter.Rating is null || t.Rating == filter.Rating)
            && (filter.FromUtc is null || (closed ? t.ClosedAtUtc >= filter.FromUtc : (t.OpenedAtUtc ?? t.CreatedAtUtc) >= filter.FromUtc))
            && (filter.ToUtc is null || (closed ? t.ClosedAtUtc <= filter.ToUtc : (t.OpenedAtUtc ?? t.CreatedAtUtc) <= filter.ToUtc)));

        return (filter.Sort switch
        {
            JournalSort.OpenedAsc => query.OrderBy(t => t.OpenedAtUtc ?? t.CreatedAtUtc).ThenBy(t => t.Id),
            JournalSort.ClosedDesc => query.OrderBy(t => t.ClosedAtUtc is null).ThenByDescending(t => t.ClosedAtUtc).ThenByDescending(t => t.Id),
            JournalSort.ClosedAsc => query.OrderBy(t => t.ClosedAtUtc is null).ThenBy(t => t.ClosedAtUtc).ThenBy(t => t.Id),
            _ => query.OrderByDescending(t => t.OpenedAtUtc ?? t.CreatedAtUtc).ThenByDescending(t => t.Id),
        }).ToList();
    }

    private IEnumerable<Trade> Owned(Guid ownerUserId, bool includeDeleted) =>
        Items.Where(t => t.OwnerUserId == ownerUserId && (includeDeleted || !t.IsDeleted));
}
