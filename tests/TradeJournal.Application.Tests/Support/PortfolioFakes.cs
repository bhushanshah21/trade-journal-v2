using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Portfolios;
using TradeJournal.Domain.Portfolios;

namespace TradeJournal.Application.Tests.Support;

public sealed class FakeClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
}

/// <summary>In-memory portfolios. Saving bumps the version, like PostgreSQL's xmin.</summary>
public sealed class InMemoryPortfolios : IPortfolioRepository
{
    public List<Portfolio> Items { get; } = [];

    public int Saves { get; private set; }

    public Task<IReadOnlyList<Portfolio>> ListForOwnerAsync(Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Portfolio>>(Owned(ownerUserId, includeDeleted).OrderBy(p => p.Name, StringComparer.Ordinal).ToList());

    public Task<Portfolio?> GetForOwnerAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken) =>
        Task.FromResult(Owned(ownerUserId, includeDeleted).SingleOrDefault(p => p.Id == id));

    public Task<Portfolio?> GetForUpdateAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken) =>
        GetForOwnerAsync(id, ownerUserId, includeDeleted, cancellationToken);

    public Task<string?> FindActiveNameAsync(Guid ownerUserId, string name, Guid? exceptId, CancellationToken cancellationToken) =>
        Task.FromResult(Owned(ownerUserId, includeDeleted: false)
            .Where(p => string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase) && p.Id != exceptId)
            .Select(p => p.Name)
            .FirstOrDefault());

    public void Add(Portfolio portfolio) => Items.Add(portfolio);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Saves++;
        foreach (var p in Items)
        {
            SetVersion(p, p.Version + 1);
        }

        return Task.CompletedTask;
    }

    /// <summary>Adds a stored portfolio for <paramref name="owner"/>.</summary>
    public Portfolio Seed(Guid owner, string name = "Main", decimal balance = 25_000m, string currency = "USD", bool deleted = false)
    {
        var p = new Portfolio(owner, PortfolioName.Create(name), Currency.FromCode(currency), balance, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        if (deleted)
        {
            p.Delete(owner, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero));
        }

        SetVersion(p, 1);
        Items.Add(p);
        return p;
    }

    private static void SetVersion(Portfolio p, uint version) =>
        typeof(Portfolio).GetProperty(nameof(Portfolio.Version))!.SetValue(p, version);

    private IEnumerable<Portfolio> Owned(Guid ownerUserId, bool includeDeleted) =>
        Items.Where(p => p.OwnerUserId == ownerUserId && (includeDeleted || !p.IsDeleted));
}
