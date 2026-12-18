using FluentValidation;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Portfolios;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Journal;

/// <summary>
/// A journal card. Built only by <see cref="TradeMapper"/>. <see cref="NetPnl"/> is null while the owner hides dollar
/// amounts (or before the first fill); while hidden <see cref="ScreenshotsDeferred"/> is true and the page shows a
/// placeholder for <see cref="FirstScreenshot"/> until the user asks for it.
/// </summary>
public sealed record JournalCardDto(
    Guid Id,
    Guid PortfolioId,
    string PortfolioName,
    string CurrencyCode,
    InstrumentType Instrument,
    string DisplayName,
    TradeDirection Direction,
    TradeStyle Style,
    TradeStatus Status,
    string? Setup,
    IReadOnlyList<LabelDto> Labels,
    int? Rating,
    decimal? RMultiple,
    decimal? PnlPercent,
    decimal? NetPnl,
    string? NotesExcerpt,
    ScreenshotDto? FirstScreenshot,
    int ScreenshotCount,
    bool ScreenshotsDeferred,
    bool AmountsHidden,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? OpenedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    bool IsDeleted);

/// <summary>A page of the signed-in user's journal cards matching the filter, in its sort (newest opened first by default).</summary>
public sealed record ListMyJournalQuery(JournalFilter Filter, int PageIndex = 0, int PageSize = 20) : IRequest<PagedResult<JournalCardDto>>;

public sealed class ListMyJournalValidator : AbstractValidator<ListMyJournalQuery>
{
    public const int MaxPageSize = 100;

    public ListMyJournalValidator()
    {
        RuleFor(q => q.Filter).NotNull().SetValidator(new JournalFilterValidator());
        RuleFor(q => q.PageIndex).InclusiveBetween(0, 100_000);
        RuleFor(q => q.PageSize).InclusiveBetween(1, MaxPageSize);
    }
}

public sealed class ListMyJournalHandler(ICurrentUser currentUser, ITradeRepository trades, TradeMapper mapper, IDateTimeProvider clock)
    : IRequestHandler<ListMyJournalQuery, PagedResult<JournalCardDto>>
{
    public async Task<PagedResult<JournalCardDto>> Handle(ListMyJournalQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var page = await JournalPaging.PageAsync(trades, currentUser.RequireUserId(), request.Filter, request.PageIndex, request.PageSize, clock.UtcNow, cancellationToken)
            .ConfigureAwait(false);
        var items = await mapper.ToCardsAsync(page.Items, cancellationToken).ConfigureAwait(false);
        return new PagedResult<JournalCardDto>(items, page.TotalCount, page.PageIndex, page.PageSize);
    }
}

/// <summary>
/// Stats for the signed-in user's closed trades matching the filter. <see cref="TimeZoneId"/> (the browser's, IANA or
/// Windows) places the month and weekday breakdowns; an unknown or missing one falls back to UTC.
/// </summary>
public sealed record GetMyJournalStatsQuery(JournalFilter Filter, string? TimeZoneId) : IRequest<JournalStatsDto>;

public sealed class GetMyJournalStatsValidator : AbstractValidator<GetMyJournalStatsQuery>
{
    public GetMyJournalStatsValidator()
    {
        RuleFor(q => q.Filter).NotNull().SetValidator(new JournalFilterValidator());
        RuleFor(q => q.TimeZoneId).MaximumLength(100);
    }
}

public sealed class GetMyJournalStatsHandler(
    ICurrentUser currentUser,
    ITradeRepository trades,
    ITradeLabelRepository labels,
    IPortfolioRepository portfolios,
    TradeMapper mapper,
    IDateTimeProvider clock) : IRequestHandler<GetMyJournalStatsQuery, JournalStatsDto>
{
    public async Task<JournalStatsDto> Handle(GetMyJournalStatsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var hidden = await mapper.AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        var owned = (await portfolios.ListForOwnerAsync(owner, includeDeleted: true, cancellationToken).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var matching = await trades.ListForJournalAsync(owner, request.Filter, cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;

        var calculated = JournalFilterApplier.Apply(
            matching.Select(t => (t, TradeCalculator.Calculate(t, owned.GetValueOrDefault(t.PortfolioId)?.StartingBalance, now))),
            request.Filter);
        var input = calculated.Select(i =>
        {
            var portfolio = owned.GetValueOrDefault(i.Trade.PortfolioId);
            return new JournalStatsTrade(
                i.Trade,
                i.Metrics,
                i.Trade.PortfolioId,
                portfolio?.Name ?? string.Empty,
                portfolio?.CurrencyCode ?? Currency.Default.Code,
                portfolio?.StartingBalance);
        }).ToList();

        var labelIds = input.SelectMany(t => t.Trade.LabelIds).Distinct().ToList();
        var used = await labels.GetForOwnerAsync(labelIds, owner, cancellationToken).ConfigureAwait(false);
        var stats = JournalStatsCalculator.Calculate(input, used.ToList(), TimeZones.FindOrUtc(request.TimeZoneId));
        return JournalStatsMapper.Map(stats, hidden);
    }
}

/// <summary>Paging over the filter: in SQL, or after the calculation when the filter or sort needs calculated figures.</summary>
internal static class JournalPaging
{
    public static async Task<PagedResult<Trade>> PageAsync(
        ITradeRepository trades, Guid owner, JournalFilter filter, int pageIndex, int pageSize, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        if (!filter.NeedsCalculation)
        {
            return await trades.ListForOwnerAsync(owner, filter, pageIndex, pageSize, cancellationToken).ConfigureAwait(false);
        }

        var all = await trades.ListForJournalAsync(owner, filter, cancellationToken).ConfigureAwait(false);
        var matching = JournalFilterApplier.Apply(all, filter, nowUtc);
        return new PagedResult<Trade>(matching.Skip(pageIndex * pageSize).Take(pageSize).ToList(), matching.Count, pageIndex, pageSize);
    }
}

/// <summary>Time zone lookup that never throws.</summary>
public static class TimeZones
{
    public static TimeZoneInfo FindOrUtc(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return TimeZoneInfo.Utc;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id.Trim());
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}
