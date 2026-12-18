using TradeJournal.Application.Journal;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Web.Infrastructure;

namespace TradeJournal.Web.Components.Pages.Journal;

/// <summary>
/// The filter as the trades grid, the journal view and the stats page hold it, and as it lives in the page URL. Dates are
/// the user's calendar days; they become a UTC range in the browser's time zone only when the filter is sent. A null
/// <see cref="DateBasis"/> means the page's default (open date for the grid and the journal, close date for stats).
/// </summary>
public sealed record JournalFilterModel
{
    public static readonly JournalFilterModel Empty = new();

    public Guid? PortfolioId { get; init; }

    public InstrumentType? Instrument { get; init; }

    public TradeStatus? Status { get; init; }

    public string? Symbol { get; init; }

    public TradeDirection? Direction { get; init; }

    public TradeStyle? Style { get; init; }

    public string? Setup { get; init; }

    public IReadOnlyList<Guid> TagIds { get; init; } = [];

    public IReadOnlyList<Guid> MistakeIds { get; init; } = [];

    public TradeOutcome? Outcome { get; init; }

    public bool? HasStop { get; init; }

    public int? Rating { get; init; }

    public JournalDateBasis? DateBasis { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public bool IncludeDeleted { get; init; }

    /// <summary>True when anything narrows the trades (the date basis alone doesn't).</summary>
    public bool IsFiltered =>
        PortfolioId is not null || Instrument is not null || Status is not null || !string.IsNullOrWhiteSpace(Symbol) || Direction is not null
        || Style is not null || !string.IsNullOrWhiteSpace(Setup) || TagIds.Count > 0 || MistakeIds.Count > 0 || Outcome is not null
        || HasStop is not null || Rating is not null || From is not null || To is not null || IncludeDeleted;

    /// <summary>The Application filter: the calendar days become the start of the first and the end of the last day in the browser's time zone.</summary>
    public JournalFilter ToFilter(BrowserTime time, JournalDateBasis defaultBasis, JournalSort sort = JournalSort.OpenedDesc)
    {
        ArgumentNullException.ThrowIfNull(time);
        return new JournalFilter(
            PortfolioId,
            Instrument,
            Status,
            string.IsNullOrWhiteSpace(Symbol) ? null : Symbol,
            Direction,
            Style,
            string.IsNullOrWhiteSpace(Setup) ? null : Setup,
            TagIds,
            MistakeIds,
            Outcome,
            HasStop,
            Rating,
            DateBasis ?? defaultBasis,
            From is { } from ? time.StartOfLocalDayUtc(from.ToDateTime(TimeOnly.MinValue)) : null,
            To is { } to ? time.EndOfLocalDayUtc(to.ToDateTime(TimeOnly.MinValue)) : null,
            IncludeDeleted,
            sort);
    }

    /// <summary>Same filter, compared by what it puts in the URL (the label lists compare by their ids).</summary>
    public bool SameAs(JournalFilterModel? other) =>
        other is not null && string.Equals(JournalFilterQueryString.Write(this), JournalFilterQueryString.Write(other), StringComparison.Ordinal);
}
