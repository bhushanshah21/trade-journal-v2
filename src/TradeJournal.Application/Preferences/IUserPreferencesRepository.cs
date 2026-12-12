namespace TradeJournal.Application.Preferences;

public interface IUserPreferencesRepository
{
    Task<bool> GetHideDollarAmountsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Hide-$ flags for several users; users without a row are reported as false.</summary>
    Task<IReadOnlyDictionary<Guid, bool>> GetHideDollarAmountsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>Creates or updates the user's row. Audited in the same save.</summary>
    Task SetHideDollarAmountsAsync(Guid userId, bool hide, CancellationToken cancellationToken);
}
