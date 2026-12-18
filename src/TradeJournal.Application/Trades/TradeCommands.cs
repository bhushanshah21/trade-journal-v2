using FluentValidation;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Settings;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Trades;

/// <summary>
/// Creates a trade in one of the signed-in user's portfolios. Without <see cref="FirstFill"/> it is Planned; with it, Open.
/// A null <see cref="Style"/> leaves the style automatic (Day unless the trade closes on a later New York date).
/// An option needs its <see cref="Contract"/>, and its prices are premiums and its quantity whole contracts; a stock
/// takes no contract. The instrument can't change afterwards.
/// </summary>
public sealed record CreateTradeCommand(
    Guid PortfolioId,
    string Symbol,
    TradeDirection Direction,
    TradeStyle? Style,
    decimal? PlannedEntryPrice,
    decimal? InitialStop,
    IReadOnlyList<TargetRow> Targets,
    string? Setup,
    string? Notes,
    int? Rating,
    FirstFillInput? FirstFill,
    InstrumentType Instrument = InstrumentType.Stock,
    OptionContractInput? Contract = null,
    IReadOnlyList<string>? TagNames = null,
    IReadOnlyList<string>? MistakeNames = null) : IRequest<Guid>;

public sealed class CreateTradeValidator : AbstractValidator<CreateTradeCommand>
{
    public CreateTradeValidator(IDateTimeProvider clock)
    {
        RuleFor(c => c.PortfolioId).NotEmpty().WithMessage(TradeMessages.ChoosePortfolio);
        LabelRules.Names(this, c => c.TagNames, c => c.MistakeNames);
        TradeRules.Symbol(RuleFor(c => c.Symbol));
        RuleFor(c => c.Direction).IsInEnum();
        RuleFor(c => c.Style).IsInEnum();
        TradeRules.OptionalPrice(RuleFor(c => c.PlannedEntryPrice), "Planned entry");
        TradeRules.OptionalPrice(RuleFor(c => c.InitialStop), "Stop");
        RuleFor(c => c.Targets).NotNull();
        TradeRules.Targets(RuleFor(c => c.Targets));
        TradeRules.Setup(RuleFor(c => c.Setup));
        TradeRules.Notes(RuleFor(c => c.Notes));
        TradeRules.Rating(RuleFor(c => c.Rating));
        When(c => c.FirstFill is not null, () =>
        {
            TradeRules.Quantity(RuleFor(c => c.FirstFill!.Quantity));
            TradeRules.Price(RuleFor(c => c.FirstFill!.Price), "Price");
            TradeRules.Fees(RuleFor(c => c.FirstFill!.Fees));
        });
        RuleFor(c => c.Instrument).IsInEnum();
        When(c => c.Instrument == InstrumentType.Option, () =>
        {
            RuleFor(c => c.Contract)
                .NotNull().WithMessage("Enter the option's contract: call or put, strike, expiration and multiplier.")
                .SetValidator(new OptionContractInputValidator(clock)!);
            When(c => c.FirstFill is not null, () => TradeRules.Contracts(RuleFor(c => c.FirstFill!.Quantity)));
        });
        RuleFor(c => c.Contract).Custom((contract, context) =>
        {
            if (context.InstanceToValidate.Instrument == InstrumentType.Stock && contract is not null)
            {
                var field = contract.Strike is null ? nameof(CreateTradeCommand.Contract) : $"{nameof(CreateTradeCommand.Contract)}.{nameof(OptionContractInput.Strike)}";
                context.AddFailure(field, "A stock trade has no option contract.");
            }
        });
    }
}

public sealed class CreateTradeHandler(
    ICurrentUser currentUser,
    IPortfolioRepository portfolios,
    ITradeRepository trades,
    ITradeLabelRepository labels,
    IAppSettingsRepository settings,
    TradeMapper mapper,
    IDateTimeProvider clock) : IRequestHandler<CreateTradeCommand, Guid>
{
    public async Task<Guid> Handle(CreateTradeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var portfolio = await portfolios.GetForOwnerAsync(request.PortfolioId, owner, includeDeleted: false, cancellationToken).ConfigureAwait(false)
            ?? throw new BusinessRuleException(TradeMessages.ChoosePortfolio);
        var now = clock.UtcNow;
        var hidden = await mapper.AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        var setting = await TradeMapper.TargetCountAsync(settings, cancellationToken).ConfigureAwait(false);
        TradeRules.EnsureTargetRowCount(request.Targets, setting);
        if (request.FirstFill is { } first)
        {
            TradeRules.EnsureFeesFit(first.Fees, portfolio.CurrencyCode, "FirstFill.Fees");
            TradeRules.EnsureNotInFuture(first.ExecutedAtUtc, now, "FirstFill.ExecutedAtUtc");
        }

        var trade = TradeRules.Domain(
            () => new Trade(
                owner,
                portfolio.Id,
                Symbol.Create(request.Symbol),
                request.Direction,
                request.Style,
                Price.CreateOptional(request.PlannedEntryPrice),
                request.Setup,
                request.Notes,
                Rating.CreateOptional(request.Rating),
                now,
                request.Instrument,
                request.Instrument == InstrumentType.Option ? request.Contract?.ToContract(now) : null),
            hidden);

        if (request.FirstFill is { } fill)
        {
            TradeRules.Domain(
                () => trade.AddFill(trade.EntrySide, Quantity.Create(fill.Quantity), Price.Create(fill.Price), fill.Fees, fill.ExecutedAtUtc, now),
                hidden);
        }

        if (request.InitialStop is { } stop)
        {
            TradeRules.OnField(TradeRules.InitialStopField, () => trade.SetInitialStop(Price.Create(stop), now));
        }

        TradeRules.OnField(TradeRules.TargetsField, () => trade.SetTargets(TradeRules.ToInputs(request.Targets), setting, now));

        var (all, created) = await LabelRules.ResolveAsync(labels, owner, request.TagNames, request.MistakeNames, now, cancellationToken).ConfigureAwait(false);
        TradeRules.Domain(() => trade.SetLabels(all, now), hidden);

        trades.Add(trade);
        trades.AddLabels(created);
        await trades.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return trade.Id;
    }
}

/// <summary>
/// Edits the plan and journal fields of one of the signed-in user's trades. A null <see cref="Style"/> keeps the current
/// style; a value sets it by hand.
/// </summary>
public sealed record UpdateTradeDetailsCommand(
    Guid Id,
    TradeStyle? Style,
    decimal? PlannedEntryPrice,
    string? Setup,
    string? Notes,
    int? Rating,
    uint Version) : IRequest<Unit>;

public sealed class UpdateTradeDetailsValidator : AbstractValidator<UpdateTradeDetailsCommand>
{
    public UpdateTradeDetailsValidator()
    {
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.Style).IsInEnum();
        TradeRules.OptionalPrice(RuleFor(c => c.PlannedEntryPrice), "Planned entry");
        TradeRules.Setup(RuleFor(c => c.Setup));
        TradeRules.Notes(RuleFor(c => c.Notes));
        TradeRules.Rating(RuleFor(c => c.Rating));
    }
}

public sealed class UpdateTradeDetailsHandler(ICurrentUser currentUser, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<UpdateTradeDetailsCommand, Unit>
{
    public async Task<Unit> Handle(UpdateTradeDetailsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.Id, request.Version, cancellationToken).ConfigureAwait(false);
        var changed = TradeRules.OnField(TradeRules.PlannedEntryField, () => trade.EditDetails(
            request.Style,
            Price.CreateOptional(request.PlannedEntryPrice),
            request.Setup,
            request.Notes,
            Rating.CreateOptional(request.Rating),
            clock.UtcNow));
        return await TradeLoad.SaveIfAsync(trades, changed, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Replaces the targets of one of the signed-in user's trades.</summary>
public sealed record SetTradeTargetsCommand(Guid Id, IReadOnlyList<TargetRow> Targets, uint Version) : IRequest<Unit>;

public sealed class SetTradeTargetsValidator : AbstractValidator<SetTradeTargetsCommand>
{
    public SetTradeTargetsValidator()
    {
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.Targets).NotNull();
        TradeRules.Targets(RuleFor(c => c.Targets));
    }
}

public sealed class SetTradeTargetsHandler(ICurrentUser currentUser, ITradeRepository trades, IAppSettingsRepository settings, IDateTimeProvider clock)
    : IRequestHandler<SetTradeTargetsCommand, Unit>
{
    public async Task<Unit> Handle(SetTradeTargetsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.Id, request.Version, cancellationToken).ConfigureAwait(false);
        var setting = await TradeMapper.TargetCountAsync(settings, cancellationToken).ConfigureAwait(false);
        TradeRules.EnsureTargetRowCount(request.Targets, trade.AllowedTargetRows(setting));
        var changed = TradeRules.OnField(TradeRules.TargetsField, () => trade.SetTargets(TradeRules.ToInputs(request.Targets), setting, clock.UtcNow));
        return await TradeLoad.SaveIfAsync(trades, changed, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Adds a fill to one of the signed-in user's trades: exactly one of <see cref="Quantity"/> or <see cref="PercentOfOpen"/>
/// (1 to 100, exits only; 100 closes the position). For an option the quantity is whole contracts and an exit by % rounds
/// down to whole contracts; an option exit's <see cref="Reason"/> can be Exercised (bought options) or Assigned (sold
/// options). An expiry goes through <see cref="CloseAsExpiredCommand"/>. Returns the fill's id.
/// </summary>
public sealed record AddFillCommand(
    Guid Id,
    FillSide Side,
    decimal? Quantity,
    decimal? PercentOfOpen,
    decimal Price,
    decimal Fees,
    DateTimeOffset ExecutedAtUtc,
    uint Version,
    FillReason Reason = FillReason.Trade) : IRequest<Guid>;

public sealed class AddFillValidator : AbstractValidator<AddFillCommand>
{
    public AddFillValidator()
    {
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.Side).IsInEnum();
        RuleFor(c => c)
            .Must(c => c.Quantity is null != c.PercentOfOpen is null)
            .OverridePropertyName(nameof(AddFillCommand.Quantity))
            .WithMessage("Enter a quantity or a % of the open position.");
        TradeRules.Quantity(RuleFor(c => c.Quantity));
        RuleFor(c => c.PercentOfOpen).Custom((value, context) =>
        {
            if (value is { } v && ExitPercent.Check(v) is { } error)
            {
                context.AddFailure(error);
            }
        });
        TradeRules.Price(RuleFor(c => c.Price), "Price");
        TradeRules.Fees(RuleFor(c => c.Fees));
        TradeRules.Reason(RuleFor(c => c.Reason));
    }
}

public sealed class AddFillHandler(
    ICurrentUser currentUser,
    ITradeRepository trades,
    IPortfolioRepository portfolios,
    TradeMapper mapper,
    IDateTimeProvider clock) : IRequestHandler<AddFillCommand, Guid>
{
    public async Task<Guid> Handle(AddFillCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.Id, request.Version, cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var hidden = await mapper.AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        await TradeLoad.EnsureFeesFitAsync(portfolios, trade, request.Fees, nameof(AddFillCommand.Fees), cancellationToken).ConfigureAwait(false);
        TradeRules.EnsureNotInFuture(request.ExecutedAtUtc, now, nameof(AddFillCommand.ExecutedAtUtc));
        TradeRules.EnsureContracts(trade, request.Quantity, nameof(AddFillCommand.Quantity));

        TradeFill fill;
        if (request.PercentOfOpen is { } percent)
        {
            if (request.Side != trade.ExitSide)
            {
                throw TradeRules.Field(nameof(AddFillCommand.PercentOfOpen), "A % of the open position is only for exits.");
            }

            fill = TradeRules.Domain(
                () => trade.AddExitByPercent(percent, Price.Create(request.Price), request.Fees, request.ExecutedAtUtc, now, request.Reason),
                hidden);
        }
        else
        {
            fill = TradeRules.Domain(
                () => trade.AddFill(
                    request.Side, Quantity.Create(request.Quantity!.Value), Price.Create(request.Price), request.Fees, request.ExecutedAtUtc, now, request.Reason),
                hidden);
        }

        await trades.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return fill.Id;
    }
}

/// <summary>
/// Edits a fill of one of the signed-in user's trades. A null <see cref="Quantity"/> or <see cref="Fees"/> keeps the stored
/// value (the dialog sends null while dollar amounts are hidden). <see cref="Reason"/> follows the same rules as on
/// <see cref="AddFillCommand"/>; an expiry fill can't be edited (delete it instead).
/// </summary>
public sealed record UpdateFillCommand(
    Guid Id,
    Guid FillId,
    FillSide Side,
    decimal? Quantity,
    decimal Price,
    decimal? Fees,
    DateTimeOffset ExecutedAtUtc,
    uint Version,
    FillReason Reason = FillReason.Trade) : IRequest<Unit>;

public sealed class UpdateFillValidator : AbstractValidator<UpdateFillCommand>
{
    public UpdateFillValidator()
    {
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.FillId).NotEmpty();
        RuleFor(c => c.Side).IsInEnum();
        TradeRules.Quantity(RuleFor(c => c.Quantity));
        TradeRules.Price(RuleFor(c => c.Price), "Price");
        TradeRules.Fees(RuleFor(c => c.Fees));
        TradeRules.Reason(RuleFor(c => c.Reason));
    }
}

public sealed class UpdateFillHandler(
    ICurrentUser currentUser,
    ITradeRepository trades,
    IPortfolioRepository portfolios,
    TradeMapper mapper,
    IDateTimeProvider clock) : IRequestHandler<UpdateFillCommand, Unit>
{
    public async Task<Unit> Handle(UpdateFillCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.Id, request.Version, cancellationToken).ConfigureAwait(false);
        if (!trade.HasFill(request.FillId))
        {
            throw new NotFoundException(TradeMessages.FillNotFound);
        }

        var hidden = await mapper.AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        await TradeLoad.EnsureFeesFitAsync(portfolios, trade, request.Fees, nameof(UpdateFillCommand.Fees), cancellationToken).ConfigureAwait(false);
        TradeRules.EnsureContracts(trade, request.Quantity, nameof(UpdateFillCommand.Quantity));
        var changed = TradeRules.Domain(
            () => trade.EditFill(
                request.FillId,
                request.Side,
                request.Quantity is { } q ? Quantity.Create(q) : null,
                Price.Create(request.Price),
                request.Fees,
                request.ExecutedAtUtc,
                clock.UtcNow,
                request.Reason),
            hidden);
        return await TradeLoad.SaveIfAsync(trades, changed, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Deletes a fill of one of the signed-in user's trades (a real delete, audited with its values).</summary>
public sealed record DeleteFillCommand(Guid Id, Guid FillId, uint Version) : IRequest<Unit>;

public sealed class DeleteFillHandler(ICurrentUser currentUser, ITradeRepository trades, TradeMapper mapper, IDateTimeProvider clock)
    : IRequestHandler<DeleteFillCommand, Unit>
{
    public async Task<Unit> Handle(DeleteFillCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.Id, request.Version, cancellationToken).ConfigureAwait(false);
        if (!trade.HasFill(request.FillId))
        {
            throw new NotFoundException(TradeMessages.FillNotFound);
        }

        var hidden = await mapper.AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        TradeRules.Domain(() => { trade.RemoveFill(request.FillId, clock.UtcNow); return true; }, hidden);
        await trades.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

/// <summary>Sets or corrects the initial stop of one of the signed-in user's trades. A null price clears every stop.</summary>
public sealed record SetInitialStopCommand(Guid Id, decimal? Price, uint Version) : IRequest<Unit>;

public sealed class SetInitialStopValidator : AbstractValidator<SetInitialStopCommand>
{
    public SetInitialStopValidator()
    {
        RuleFor(c => c.Id).NotEmpty();
        TradeRules.OptionalPrice(RuleFor(c => c.Price), "Stop");
    }
}

public sealed class SetInitialStopHandler(ICurrentUser currentUser, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<SetInitialStopCommand, Unit>
{
    public async Task<Unit> Handle(SetInitialStopCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.Id, request.Version, cancellationToken).ConfigureAwait(false);
        var changed = TradeRules.OnField(nameof(SetInitialStopCommand.Price), () => trade.SetInitialStop(Price.CreateOptional(request.Price), clock.UtcNow));
        return await TradeLoad.SaveIfAsync(trades, changed, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Moves the stop of one of the signed-in user's trades (for example a trailing stop).</summary>
public sealed record MoveStopCommand(Guid Id, decimal Price, uint Version) : IRequest<Unit>;

public sealed class MoveStopValidator : AbstractValidator<MoveStopCommand>
{
    public MoveStopValidator()
    {
        RuleFor(c => c.Id).NotEmpty();
        TradeRules.Price(RuleFor(c => c.Price), "Stop");
    }
}

public sealed class MoveStopHandler(ICurrentUser currentUser, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<MoveStopCommand, Unit>
{
    public async Task<Unit> Handle(MoveStopCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.Id, request.Version, cancellationToken).ConfigureAwait(false);
        TradeRules.Domain(() => trade.MoveStop(Price.Create(request.Price), clock.UtcNow), amountsHidden: true);
        await trades.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

/// <summary>Removes the latest stop move of one of the signed-in user's trades.</summary>
public sealed record UndoStopMoveCommand(Guid Id, uint Version) : IRequest<Unit>;

public sealed class UndoStopMoveHandler(ICurrentUser currentUser, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<UndoStopMoveCommand, Unit>
{
    public async Task<Unit> Handle(UndoStopMoveCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.Id, request.Version, cancellationToken).ConfigureAwait(false);
        TradeRules.Domain(() => { trade.UndoLastStopMove(clock.UtcNow); return true; }, amountsHidden: true);
        await trades.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

/// <summary>Soft-deletes one of the signed-in user's trades. Its fills, stops and targets stay; it can be restored.</summary>
public sealed record DeleteTradeCommand(Guid Id, uint Version) : IRequest<Unit>;

public sealed class DeleteTradeHandler(ICurrentUser currentUser, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<DeleteTradeCommand, Unit>
{
    public async Task<Unit> Handle(DeleteTradeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.Id, request.Version, cancellationToken).ConfigureAwait(false);
        TradeRules.Domain(() => { trade.Delete(owner, clock.UtcNow); return true; }, amountsHidden: true);
        await trades.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

/// <summary>Restores one of the signed-in user's deleted trades, unless its portfolio is deleted.</summary>
public sealed record RestoreTradeCommand(Guid Id) : IRequest<Unit>;

public sealed class RestoreTradeHandler(ICurrentUser currentUser, ITradeRepository trades, IPortfolioRepository portfolios, IDateTimeProvider clock)
    : IRequestHandler<RestoreTradeCommand, Unit>
{
    public async Task<Unit> Handle(RestoreTradeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var trade = await trades.GetForUpdateAsync(request.Id, owner, includeDeleted: true, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(TradeMessages.NotFound);
        if (!trade.IsDeleted)
        {
            throw new BusinessRuleException(TradeMessages.NotDeleted);
        }

        if (await portfolios.GetForOwnerAsync(trade.PortfolioId, owner, includeDeleted: false, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new BusinessRuleException(TradeMessages.RestorePortfolioFirst);
        }

        TradeRules.Domain(() => { trade.Restore(clock.UtcNow); return true; }, amountsHidden: true);
        await trades.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

/// <summary>Loading and saving shared by the trade command handlers.</summary>
internal static class TradeLoad
{
    /// <summary>The owner's active trade for a change, checked against the version the user loaded.</summary>
    public static async Task<Trade> ForUpdateAsync(ICurrentUser currentUser, ITradeRepository trades, Guid id, uint version, CancellationToken cancellationToken)
    {
        var owner = currentUser.RequireUserId();
        var trade = await trades.GetForUpdateAsync(id, owner, includeDeleted: false, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(TradeMessages.NotFound);
        TradeRules.EnsureVersion(trade, version);
        return trade;
    }

    public static async Task<Unit> SaveIfAsync(ITradeRepository trades, bool changed, CancellationToken cancellationToken)
    {
        if (changed)
        {
            await trades.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return Unit.Value;
    }

    public static async Task EnsureFeesFitAsync(
        IPortfolioRepository portfolios, Trade trade, decimal? fees, string field, CancellationToken cancellationToken)
    {
        if (fees is null)
        {
            return;
        }

        var portfolio = await portfolios.GetForOwnerAsync(trade.PortfolioId, trade.OwnerUserId, includeDeleted: true, cancellationToken).ConfigureAwait(false);
        if (portfolio is not null)
        {
            TradeRules.EnsureFeesFit(fees, portfolio.CurrencyCode, field);
        }
    }
}
