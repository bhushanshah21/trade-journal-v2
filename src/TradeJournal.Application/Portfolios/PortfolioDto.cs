namespace TradeJournal.Application.Portfolios;

/// <summary>
/// A portfolio as sent to the UI. Built only by <see cref="PortfolioMapper"/>: when the signed-in user hides dollar
/// amounts, <see cref="StartingBalance"/> is null and <see cref="AmountsHidden"/> is true, so the value never leaves the server.
/// </summary>
/// <param name="Version">The row version, to send back with an edit or a delete so a concurrent change is detected.</param>
public sealed record PortfolioDto(
    Guid Id,
    string Name,
    string CurrencyCode,
    decimal? StartingBalance,
    bool AmountsHidden,
    bool IsDeleted,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? DeletedAtUtc,
    uint Version);
