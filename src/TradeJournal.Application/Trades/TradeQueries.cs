using FluentValidation;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Settings;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Trades;

/// <summary>A page of the signed-in user's own trades matching the filter, in its sort (page index starts at 0).</summary>
public sealed record ListMyTradesQuery(JournalFilter Filter, int PageIndex = 0, int PageSize = 25) : IRequest<PagedResult<TradeSummaryDto>>;

public sealed class ListMyTradesValidator : AbstractValidator<ListMyTradesQuery>
{
    public const int MaxPageSize = 100;

    public ListMyTradesValidator()
    {
        RuleFor(q => q.Filter).NotNull().SetValidator(new JournalFilterValidator());
        RuleFor(q => q.PageIndex).InclusiveBetween(0, 100_000);
        RuleFor(q => q.PageSize).InclusiveBetween(1, MaxPageSize);
    }
}

public sealed class ListMyTradesHandler(ICurrentUser currentUser, ITradeRepository trades, TradeMapper mapper, IDateTimeProvider clock)
    : IRequestHandler<ListMyTradesQuery, PagedResult<TradeSummaryDto>>
{
    public async Task<PagedResult<TradeSummaryDto>> Handle(ListMyTradesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var page = await JournalPaging.PageAsync(trades, currentUser.RequireUserId(), request.Filter, request.PageIndex, request.PageSize, clock.UtcNow, cancellationToken)
            .ConfigureAwait(false);
        var items = await mapper.ToSummariesAsync(page.Items, cancellationToken).ConfigureAwait(false);
        return new PagedResult<TradeSummaryDto>(items, page.TotalCount, page.PageIndex, page.PageSize);
    }
}

/// <summary>One of the signed-in user's active trades. Missing, deleted and other users' trades are all "not found".</summary>
public sealed record GetMyTradeQuery(Guid Id) : IRequest<TradeDetailDto>;

public sealed class GetMyTradeHandler(ICurrentUser currentUser, ITradeRepository trades, TradeMapper mapper)
    : IRequestHandler<GetMyTradeQuery, TradeDetailDto>
{
    public async Task<TradeDetailDto> Handle(GetMyTradeQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var trade = await trades.GetForOwnerAsync(request.Id, owner, includeDeleted: false, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(TradeMessages.NotFound);
        return await mapper.ToDetailAsync(trade, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>What the new trade form needs: the user's active portfolios and the current target count.</summary>
public sealed record GetTradeFormOptionsQuery : IRequest<TradeFormOptions>;

public sealed class GetTradeFormOptionsHandler(ICurrentUser currentUser, IPortfolioRepository portfolios, IAppSettingsRepository settings, TradeMapper mapper, ITradeRepository trades)
    : IRequestHandler<GetTradeFormOptionsQuery, TradeFormOptions>
{
    public async Task<TradeFormOptions> Handle(GetTradeFormOptionsQuery request, CancellationToken cancellationToken)
    {
        var owner = currentUser.RequireUserId();
        var active = await portfolios.ListForOwnerAsync(owner, includeDeleted: false, cancellationToken).ConfigureAwait(false);
        var count = await TradeMapper.TargetCountAsync(settings, cancellationToken).ConfigureAwait(false);
        var hidden = await mapper.AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        var lastUsed = await trades.LastUsedPortfolioIdAsync(owner, cancellationToken).ConfigureAwait(false);
        return new TradeFormOptions(
            active.Select(p => new TradePortfolioOption(p.Id, p.Name, p.CurrencyCode)).ToList(), count, hidden, ContractMultiplier.Default)
        {
            LastUsedPortfolioId = active.Any(p => p.Id == lastUsed) ? lastUsed : null,
        };
    }
}

/// <summary>
/// The new trade form's live preview: planned R per target, and risk % and size % when a first fill is given, plus notional
/// % for an option with a strike. Values that aren't valid yet are left out rather than refused. Only %, R, size % and
/// notional % come back, so hidden amounts never reach the page. For an option, prices are premiums and the first fill's
/// quantity is contracts, scaled by <see cref="Multiplier"/> (default 100).
/// </summary>
public sealed record PreviewTradeQuery(
    Guid? PortfolioId,
    decimal? PlannedEntryPrice,
    decimal? InitialStop,
    IReadOnlyList<TargetRow> Targets,
    decimal? FirstFillQuantity,
    decimal? FirstFillPrice,
    InstrumentType Instrument = InstrumentType.Stock,
    decimal? Strike = null,
    int? Multiplier = null) : IRequest<TradePreviewDto>;

public sealed class PreviewTradeHandler(ICurrentUser currentUser, IPortfolioRepository portfolios)
    : IRequestHandler<PreviewTradeQuery, TradePreviewDto>
{
    public async Task<TradePreviewDto> Handle(PreviewTradeQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        decimal? balance = null;
        if (request.PortfolioId is { } portfolioId)
        {
            balance = (await portfolios.GetForOwnerAsync(portfolioId, owner, includeDeleted: false, cancellationToken).ConfigureAwait(false))?.StartingBalance;
        }

        static decimal? Positive(decimal? v) => v is > 0m and <= Price.Max ? v : null;
        var targets = (request.Targets ?? [])
            .Where(t => Positive(t.Price) is not null && t.Percent is > 0m and <= 100m)
            .Select(t => (t.Number, t.Price!.Value, t.Percent!.Value));
        var option = request.Instrument == InstrumentType.Option;
        var quantity = request.FirstFillQuantity is { } q && Quantity.Check(q) is null && (!option || ContractQuantity.Check(q) is null) ? q : (decimal?)null;
        var multiplier = option
            ? request.Multiplier is { } m && ContractMultiplier.Check(m) is null ? m : ContractMultiplier.Default
            : ContractMultiplier.Stock;
        var strike = option && request.Strike is { } k && Strike.Check(k) is null ? k : (decimal?)null;

        var preview = TradeCalculator.Preview(
            Positive(request.PlannedEntryPrice),
            Positive(request.InitialStop),
            targets,
            quantity,
            Positive(request.FirstFillPrice),
            balance,
            multiplier,
            strike);
        return new TradePreviewDto(
            preview.RiskPercent,
            preview.PositionSizePercent,
            preview.Targets.Select(t => new TargetDto(t.Number, t.Price, t.Percent, t.PlannedR)).ToList(),
            preview.NotionalPercent);
    }
}
