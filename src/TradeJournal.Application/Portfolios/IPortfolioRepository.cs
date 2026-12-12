using TradeJournal.Domain.Portfolios;

namespace TradeJournal.Application.Portfolios;

/// <summary>
/// Portfolio storage. Every read takes the owner's id: there is no way to read a portfolio without one.
/// Deleted portfolios are left out unless <c>includeDeleted</c> is true.
/// </summary>
/// <remarks>
/// Reads are not tracked. For a change, load with <see cref="GetForUpdateAsync"/> (or <see cref="Add"/> a new one), change
/// the entity, then call <see cref="SaveChangesAsync"/>, which saves and audits in one transaction and ends the unit of work.
/// </remarks>
public interface IPortfolioRepository
{
    Task<IReadOnlyList<Portfolio>> ListForOwnerAsync(Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken);

    Task<Portfolio?> GetForOwnerAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken);

    /// <summary>Loads the owner's portfolio for a change in a new unit of work.</summary>
    Task<Portfolio?> GetForUpdateAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken);

    /// <summary>
    /// The stored name of the owner's active portfolio whose name matches <paramref name="name"/> ignoring case,
    /// other than <paramref name="exceptId"/>; null when the name is free.
    /// </summary>
    Task<string?> FindActiveNameAsync(Guid ownerUserId, string name, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>Adds a new portfolio to the current unit of work.</summary>
    void Add(Portfolio portfolio);

    /// <summary>
    /// Saves the unit of work. A name clash caught by the database becomes a <see cref="Exceptions.BusinessRuleException"/>,
    /// and a concurrent edit a <see cref="Exceptions.ConcurrencyException"/>.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
