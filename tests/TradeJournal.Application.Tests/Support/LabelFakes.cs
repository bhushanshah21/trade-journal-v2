using System.Reflection;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests.Support;

/// <summary>In-memory tags and mistakes, stored in <see cref="InMemoryTrades.Labels"/> so the trade fake sees them too.</summary>
public sealed class InMemoryLabels(InMemoryTrades trades) : ITradeLabelRepository
{
    private static readonly FieldInfo LinksField = typeof(Trade).GetField("_labelLinks", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private readonly List<TradeLabel> _pending = [];
    private readonly List<TradeLabel> _removed = [];

    public int Saves { get; private set; }

    public Task<IReadOnlyList<TradeLabelUsage>> ListForOwnerAsync(Guid ownerUserId, LabelKind? kind, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TradeLabelUsage>>(trades.Labels
            .Where(l => l.OwnerUserId == ownerUserId && (kind is null || l.Kind == kind))
            .OrderBy(l => l.Kind)
            .ThenBy(l => l.NormalizedName, StringComparer.Ordinal)
            .Select(l => new TradeLabelUsage(l, trades.Items.Count(t => !t.IsDeleted && t.LabelIds.Contains(l.Id))))
            .ToList());

    public Task<IReadOnlyList<TradeLabel>> GetForOwnerAsync(IReadOnlyCollection<Guid> ids, Guid ownerUserId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TradeLabel>>(trades.Labels.Where(l => l.OwnerUserId == ownerUserId && ids.Contains(l.Id)).ToList());

    public Task<TradeLabel?> FindByNameAsync(Guid ownerUserId, LabelKind kind, string normalizedName, CancellationToken cancellationToken) =>
        Task.FromResult(trades.Labels.SingleOrDefault(l => l.OwnerUserId == ownerUserId && l.Kind == kind && l.NormalizedName == normalizedName));

    public Task<IReadOnlyList<TradeLabel>> FindByNamesAsync(
        Guid ownerUserId, LabelKind kind, IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TradeLabel>>(trades.Labels
            .Where(l => l.OwnerUserId == ownerUserId && l.Kind == kind && normalizedNames.Contains(l.NormalizedName))
            .ToList());

    public Task<TradeLabel?> GetForUpdateAsync(Guid id, Guid ownerUserId, CancellationToken cancellationToken) =>
        Task.FromResult(trades.Labels.SingleOrDefault(l => l.Id == id && l.OwnerUserId == ownerUserId));

    public void Add(TradeLabel label) => _pending.Add(label);

    public Task RemoveAsync(TradeLabel label, CancellationToken cancellationToken)
    {
        _removed.Add(label);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Saves++;
        foreach (var label in _pending)
        {
            if (trades.Labels.Any(l => l.OwnerUserId == label.OwnerUserId && l.Kind == label.Kind && l.NormalizedName == label.NormalizedName))
            {
                _pending.Clear();
                throw new BusinessRuleException(JournalMessages.NameTaken(label.Kind, label.Name));
            }

            trades.Labels.Add(label);
        }

        foreach (var label in _removed)
        {
            // Like the real repository: links go from every trade, deleted ones included, without touching the trades.
            foreach (var trade in trades.Items)
            {
                var links = (System.Collections.IList)LinksField.GetValue(trade)!;
                foreach (var link in links.Cast<TradeLabelLink>().Where(l => l.LabelId == label.Id).ToList())
                {
                    links.Remove(link);
                }
            }

            trades.Labels.Remove(label);
        }

        _pending.Clear();
        _removed.Clear();
        return Task.CompletedTask;
    }

    /// <summary>Adds a stored label.</summary>
    public TradeLabel Seed(Guid ownerUserId, LabelKind kind, string name)
    {
        var label = new TradeLabel(ownerUserId, kind, LabelName.Create(name), DateTimeOffset.UnixEpoch);
        trades.Labels.Add(label);
        return label;
    }
}
