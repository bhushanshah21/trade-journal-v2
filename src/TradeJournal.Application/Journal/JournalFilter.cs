using FluentValidation;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Journal;

/// <summary>Which date the filter's range matches: the open date (the created date while planned) or the close date.</summary>
public enum JournalDateBasis
{
    Opened,
    Closed,
}

/// <summary>The order of a trade list. Close-date sorts put trades that aren't closed last; P&amp;L % and R sorts put trades without one last.</summary>
public enum JournalSort
{
    OpenedDesc,
    OpenedAsc,
    ClosedDesc,
    ClosedAsc,
    PnlPercentDesc,
    PnlPercentAsc,
    RDesc,
    RAsc,
}

/// <summary>
/// The one filter behind the trades grid, the journal view and the stats page. Every field is optional. Several tags (or
/// mistakes) match a trade that has all of them; a label id that isn't the user's, or isn't of that kind, matches nothing.
/// Setup matches the trimmed text ignoring case. With <see cref="JournalDateBasis.Closed"/>, a date range matches the close
/// time, so open and planned trades never match it. Outcome only matches closed trades. A null <see cref="Instrument"/> lists
/// stocks and options.
/// </summary>
/// <remarks>
/// The repository applies everything but <see cref="Outcome"/>, <see cref="HasStop"/> and the P&amp;L % and R sorts, which
/// need <see cref="TradeCalculator"/>; <see cref="JournalFilterApplier"/> applies those afterwards.
/// </remarks>
public sealed record JournalFilter(
    Guid? PortfolioId = null,
    InstrumentType? Instrument = null,
    TradeStatus? Status = null,
    string? Symbol = null,
    TradeDirection? Direction = null,
    TradeStyle? Style = null,
    string? Setup = null,
    IReadOnlyList<Guid>? TagIds = null,
    IReadOnlyList<Guid>? MistakeIds = null,
    TradeOutcome? Outcome = null,
    bool? HasStop = null,
    int? Rating = null,
    JournalDateBasis DateBasis = JournalDateBasis.Opened,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    bool IncludeDeleted = false,
    JournalSort Sort = JournalSort.OpenedDesc)
{
    public const int MaxLabelIds = 20;

    public IReadOnlyList<Guid> Tags => TagIds ?? [];

    public IReadOnlyList<Guid> Mistakes => MistakeIds ?? [];

    /// <summary>True when part of the filter or the sort needs the calculated figures, so paging has to happen after them.</summary>
    public bool NeedsCalculation => Outcome is not null || HasStop is not null || Sort is >= JournalSort.PnlPercentDesc;

    /// <summary>The setup key matched against the trade's setup: trimmed and upper case, or null for no setup filter.</summary>
    public string? SetupKey => string.IsNullOrWhiteSpace(Setup) ? null : JournalStatsCalculator.SetupKey(Setup);
}

public sealed class JournalFilterValidator : AbstractValidator<JournalFilter>
{
    public const string DateOrderMessage = "The start date must be before the end date.";
    public const string TooManyTagsMessage = "You can filter by up to 20 tags.";
    public const string TooManyMistakesMessage = "You can filter by up to 20 mistakes.";

    public JournalFilterValidator()
    {
        RuleFor(f => f.Instrument).IsInEnum();
        RuleFor(f => f.Status).IsInEnum();
        RuleFor(f => f.Direction).IsInEnum();
        RuleFor(f => f.Style).IsInEnum();
        RuleFor(f => f.Outcome).IsInEnum();
        RuleFor(f => f.DateBasis).IsInEnum();
        RuleFor(f => f.Sort).IsInEnum();
        RuleFor(f => f.Symbol).MaximumLength(100);
        TradeRules.Setup(RuleFor(f => f.Setup));
        TradeRules.Rating(RuleFor(f => f.Rating));
        RuleFor(f => f.Tags.Count).LessThanOrEqualTo(JournalFilter.MaxLabelIds).WithMessage(TooManyTagsMessage).OverridePropertyName(nameof(JournalFilter.TagIds));
        RuleFor(f => f.Mistakes.Count).LessThanOrEqualTo(JournalFilter.MaxLabelIds).WithMessage(TooManyMistakesMessage).OverridePropertyName(nameof(JournalFilter.MistakeIds));
        RuleFor(f => f)
            .Must(f => f.FromUtc is null || f.ToUtc is null || f.FromUtc <= f.ToUtc)
            .WithMessage(DateOrderMessage)
            .OverridePropertyName(nameof(JournalFilter.FromUtc));
    }
}

/// <summary>
/// The part of <see cref="JournalFilter"/> that needs calculated figures: outcome, has a stop, and the P&amp;L % and R sorts.
/// Runs after <see cref="TradeCalculator"/> on trades the repository already filtered and sorted; ties keep that order.
/// </summary>
public static class JournalFilterApplier
{
    public static IReadOnlyList<(Trade Trade, TradeMetrics Metrics)> Apply(IEnumerable<(Trade Trade, TradeMetrics Metrics)> items, JournalFilter filter)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(filter);
        var query = items;
        if (filter.Outcome is { } outcome)
        {
            query = query.Where(i => TradeOutcomes.ForClosed(i.Trade, i.Metrics) == outcome);
        }

        if (filter.HasStop is { } hasStop)
        {
            query = query.Where(i => i.Metrics.HasStop == hasStop);
        }

        return (filter.Sort switch
        {
            JournalSort.PnlPercentDesc => query.OrderBy(i => i.Metrics.PnlPercent is null).ThenByDescending(i => i.Metrics.PnlPercent),
            JournalSort.PnlPercentAsc => query.OrderBy(i => i.Metrics.PnlPercent is null).ThenBy(i => i.Metrics.PnlPercent),
            JournalSort.RDesc => query.OrderBy(i => i.Metrics.RMultiple is null).ThenByDescending(i => i.Metrics.RMultiple),
            JournalSort.RAsc => query.OrderBy(i => i.Metrics.RMultiple is null).ThenBy(i => i.Metrics.RMultiple),
            _ => query,
        }).ToList();
    }

    /// <summary>Applies the calculated part to trades, calculating each with no starting balance (no figure used here needs one).</summary>
    public static IReadOnlyList<Trade> Apply(IEnumerable<Trade> trades, JournalFilter filter, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(trades);
        return Apply(trades.Select(t => (t, TradeCalculator.Calculate(t, null, nowUtc))), filter).Select(i => i.Trade).ToList();
    }
}

/// <summary>Setup suggestions: one spelling per setup ignoring case (the most used, then the first in order), sorted by name.</summary>
public static class SetupSuggestions
{
    public static IReadOnlyList<string> From(IEnumerable<(string Setup, int Count)> used)
    {
        ArgumentNullException.ThrowIfNull(used);
        return used
            .Where(u => !string.IsNullOrWhiteSpace(u.Setup))
            .GroupBy(u => JournalStatsCalculator.SetupKey(u.Setup), StringComparer.Ordinal)
            .Select(g => g.OrderByDescending(u => u.Count).ThenBy(u => u.Setup.Trim(), StringComparer.Ordinal).First().Setup.Trim())
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s, StringComparer.Ordinal)
            .ToList();
    }
}
