using TradeJournal.Domain.Journal;

namespace TradeJournal.Application.Journal;

/// <summary>A label with the number of the owner's active trades that use it.</summary>
public sealed record TradeLabelUsage(TradeLabel Label, int TradeCount);

/// <summary>
/// Tag and mistake storage. Every read takes the owner's id: there is no way to read a label without one.
/// </summary>
/// <remarks>
/// Reads are not tracked. For a change, load with <see cref="GetForUpdateAsync"/> (or <see cref="Add"/> a new one), change
/// it or <see cref="RemoveAsync"/> it, then call <see cref="SaveChangesAsync"/>, which saves and audits in one transaction.
/// New labels created while saving a trade go through <c>ITradeRepository.AddLabels</c> instead, so they share the trade's
/// transaction.
/// </remarks>
public interface ITradeLabelRepository
{
    /// <summary>The owner's labels (of one kind, or both), by kind then name, with how many active trades use each.</summary>
    Task<IReadOnlyList<TradeLabelUsage>> ListForOwnerAsync(Guid ownerUserId, LabelKind? kind, CancellationToken cancellationToken);

    /// <summary>The owner's labels among <paramref name="ids"/>; ids of other users' labels are left out.</summary>
    Task<IReadOnlyList<TradeLabel>> GetForOwnerAsync(IReadOnlyCollection<Guid> ids, Guid ownerUserId, CancellationToken cancellationToken);

    /// <summary>The owner's label of <paramref name="kind"/> with that normalized name, if any.</summary>
    Task<TradeLabel?> FindByNameAsync(Guid ownerUserId, LabelKind kind, string normalizedName, CancellationToken cancellationToken);

    /// <summary>The owner's labels of <paramref name="kind"/> with any of the normalized names.</summary>
    Task<IReadOnlyList<TradeLabel>> FindByNamesAsync(
        Guid ownerUserId, LabelKind kind, IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken);

    /// <summary>Loads the owner's label for a change in a new unit of work.</summary>
    Task<TradeLabel?> GetForUpdateAsync(Guid id, Guid ownerUserId, CancellationToken cancellationToken);

    /// <summary>Adds a new label to a new unit of work.</summary>
    void Add(TradeLabel label);

    /// <summary>Removes a label loaded for update, and its links from every trade (each link and the label are audited).</summary>
    Task RemoveAsync(TradeLabel label, CancellationToken cancellationToken);

    /// <summary>Saves the unit of work. A name already taken for that kind becomes a <see cref="Exceptions.BusinessRuleException"/>.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
