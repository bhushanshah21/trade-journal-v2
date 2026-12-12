using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Preferences;
using TradeJournal.Domain.Portfolios;

namespace TradeJournal.Application.Portfolios;

/// <summary>
/// The one place a <see cref="PortfolioDto"/> is built. Reads the signed-in user's hide-$ preference once per call and
/// nulls every money field when it is on.
/// </summary>
public sealed class PortfolioMapper(ICurrentUser currentUser, IUserPreferencesRepository preferences)
{
    public async Task<IReadOnlyList<PortfolioDto>> ToDtosAsync(IEnumerable<Portfolio> portfolios, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(portfolios);
        var hide = await AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        return portfolios.Select(p => Map(p, hide)).ToList();
    }

    public async Task<PortfolioDto> ToDtoAsync(Portfolio portfolio, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(portfolio);
        var hide = await AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        return Map(portfolio, hide);
    }

    private async Task<bool> AmountsHiddenAsync(CancellationToken cancellationToken)
    {
        // Fail closed: with no known user, treat amounts as hidden.
        if (currentUser.UserId is not { } userId)
        {
            return true;
        }

        return await preferences.GetHideDollarAmountsAsync(userId, cancellationToken).ConfigureAwait(false);
    }

    private static PortfolioDto Map(Portfolio p, bool hide) => new(
        p.Id,
        p.Name,
        p.CurrencyCode,
        hide ? null : p.StartingBalance,
        hide,
        p.IsDeleted,
        p.CreatedAtUtc,
        p.UpdatedAtUtc,
        p.DeletedAtUtc,
        p.Version);
}
