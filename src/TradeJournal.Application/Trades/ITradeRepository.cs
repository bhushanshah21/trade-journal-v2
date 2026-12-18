using TradeJournal.Application.Auditing;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Trades;

/// <summary>
/// Filters for the trade list. Dates match the trade's open time, or its created time while it is planned. A null
/// <see cref="Instrument"/> lists stocks and options.
/// </summary>
public sealed record TradeListFilter(
    Guid? PortfolioId = null,
    TradeStatus? Status = null,
    string? Symbol = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    bool IncludeDeleted = false,
    InstrumentType? Instrument = null);

/// <summary>
/// Trade storage. Every read takes the owner's id: there is no way to read a trade without one. Trades are loaded with
/// their fills, stops, targets, tag and mistake links and screenshot metadata, never the screenshot bytes. Deleted trades
/// are left out unless <c>includeDeleted</c> is true.
/// </summary>
/// <remarks>
/// Reads are not tracked. For a change, load with <see cref="GetForUpdateAsync"/> (or <see cref="Add"/> a new one), change
/// the trade, then call <see cref="SaveChangesAsync"/>, which saves and audits in one transaction and ends the unit of work.
/// </remarks>
public interface ITradeRepository
{
    /// <summary>A page of the owner's trades, newest opened first (planned trades by created time).</summary>
    Task<PagedResult<Trade>> ListForOwnerAsync(Guid ownerUserId, TradeListFilter filter, int pageIndex, int pageSize, CancellationToken cancellationToken);

    Task<Trade?> GetForOwnerAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken);

    /// <summary>Loads the owner's trade with its children for a change in a new unit of work.</summary>
    Task<Trade?> GetForUpdateAsync(Guid id, Guid ownerUserId, bool includeDeleted, CancellationToken cancellationToken);

    /// <summary>True when the portfolio has any trade; deleted trades count only when <paramref name="includeDeleted"/> is true.</summary>
    Task<bool> PortfolioHasTradesAsync(Guid portfolioId, bool includeDeleted, CancellationToken cancellationToken);

    /// <summary>Adds a new trade (with any children it already has) to a new unit of work.</summary>
    void Add(Trade trade);

    /// <summary>
    /// Adds tags or mistakes created while saving a trade to the current unit of work (opened by <see cref="GetForUpdateAsync"/>
    /// or <see cref="Add"/>), so they are saved and audited in the trade's transaction.
    /// </summary>
    void AddLabels(IEnumerable<TradeLabel> labels);

    /// <summary>Adds a new screenshot's bytes to the current unit of work, saved with its metadata.</summary>
    void AddScreenshotContent(TradeScreenshotContent content);

    /// <summary>The bytes of one of the owner's screenshots, or null. The caller checks the trade first.</summary>
    Task<TradeScreenshotContent?> GetScreenshotContentAsync(Guid screenshotId, Guid ownerUserId, CancellationToken cancellationToken);

    /// <summary>Saves the unit of work. A concurrent edit becomes a <see cref="Exceptions.ConcurrencyException"/>.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
