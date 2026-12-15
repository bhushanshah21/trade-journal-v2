using TradeJournal.Application.Auditing;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests.Support;

/// <summary>In-memory trades. Saving bumps every version, like PostgreSQL's xmin.</summary>
public sealed class InMemoryTrades : ITradeRepository
{
    public List<Trade> Items { get; } = [];

    public int Saves { get; private set; }

    public Task<PagedResult<Trade>> ListForOwnerAsync(Guid ownerUserId, TradeListFilter filter, int pageIndex, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = Owned(ownerUserId, filter.IncludeDeleted);
        if (filter.PortfolioId is { } portfolioId)
        {
            query = query.Where(t => t.PortfolioId == portfolioId);
        }

        if (filter.Status is { } status)
        {
            query = query.Where(t => t.Status == status);
        }

        if (filter.Instrument is { } instrument)
        {
            query = query.Where(t => t.Instrument == instrument);
        }

        if (!string.IsNullOrWhiteSpace(filter.Symbol))
        {
            var symbol = Symbol.Normalize(filter.Symbol);
            query = query.Where(t => t.Symbol.StartsWith(symbol, StringComparison.Ordinal));
        }

        if (filter.FromUtc is { } from)
        {
            query = query.Where(t => (t.OpenedAtUtc ?? t.CreatedAtUtc) >= from);
        }

        if (filter.ToUtc is { } to)
        {
            query = query.Where(t => (t.OpenedAtUtc ?? t.CreatedAtUtc) <= to);
        }

        var all = query.OrderByDescending(t => t.OpenedAtUtc ?? t.CreatedAtUtc).ThenByDescending(t => t.Id).ToList();
        return Task.FromResult(new PagedResult<Trade>(all.Skip(pageIndex * pageSize).Take(pageSize).ToList(), all.Count, pageIndex, pageSize));
    }

    public Task<Trade?> GetForOwnerAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken) =>
        Task.FromResult(Owned(ownerUserId, includeDeleted).SingleOrDefault(t => t.Id == id));

    public Task<Trade?> GetForUpdateAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken) =>
        GetForOwnerAsync(id, ownerUserId, includeDeleted, cancellationToken);

    public Task<bool> PortfolioHasTradesAsync(Guid portfolioId, bool includeDeleted, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Any(t => t.PortfolioId == portfolioId && (includeDeleted || !t.IsDeleted)));

    public void Add(Trade trade) => Items.Add(trade);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Saves++;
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

    private IEnumerable<Trade> Owned(Guid ownerUserId, bool includeDeleted) =>
        Items.Where(t => t.OwnerUserId == ownerUserId && (includeDeleted || !t.IsDeleted));
}
