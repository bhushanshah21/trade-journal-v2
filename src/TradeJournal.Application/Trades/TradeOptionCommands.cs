using FluentValidation;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Messaging;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Trades;

/// <summary>
/// An option contract as typed: call or put, strike, expiration date (New York) and multiplier (default 100). The fields
/// are nullable so a missing one is refused on its own field.
/// </summary>
public sealed record OptionContractInput(OptionType? Type, decimal? Strike, DateOnly? ExpirationDate, int Multiplier = ContractMultiplier.Default)
{
    /// <summary>The domain contract (call after validation).</summary>
    public OptionContract ToContract(DateTimeOffset nowUtc) => new(
        Type ?? throw new InvalidOperationException("Validate the contract first."),
        Domain.Trades.Strike.Create(Strike ?? throw new InvalidOperationException("Validate the contract first.")),
        OptionExpiration.Create(ExpirationDate ?? throw new InvalidOperationException("Validate the contract first."), nowUtc),
        ContractMultiplier.Create(Multiplier));
}

/// <summary>The contract fields' rules, shared by the create and contract update commands. Errors are on each field.</summary>
public sealed class OptionContractInputValidator : AbstractValidator<OptionContractInput>
{
    public OptionContractInputValidator(IDateTimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        RuleFor(c => c.Type).NotNull().WithMessage("Choose call or put.").IsInEnum();
        RuleFor(c => c.Strike).Custom((value, context) =>
        {
            if (value is not { } strike)
            {
                context.AddFailure("Strike is required.");
            }
            else if (Domain.Trades.Strike.Check(strike) is { } error)
            {
                context.AddFailure(error);
            }
        });
        RuleFor(c => c.ExpirationDate).Custom((value, context) =>
        {
            if (value is not { } date)
            {
                context.AddFailure("Expiration is required.");
            }
            else if (OptionExpiration.Check(date, clock.UtcNow) is { } error)
            {
                context.AddFailure(error);
            }
        });
        RuleFor(c => c.Multiplier).Custom((value, context) =>
        {
            if (ContractMultiplier.Check(value) is { } error)
            {
                context.AddFailure(error);
            }
        });
    }
}

/// <summary>
/// Changes the contract of one of the signed-in user's option trades. Allowed only while the trade has no fills; refused
/// for a stock.
/// </summary>
public sealed record UpdateOptionContractCommand(Guid Id, OptionContractInput Contract, uint Version) : IRequest<Unit>;

public sealed class UpdateOptionContractValidator : AbstractValidator<UpdateOptionContractCommand>
{
    public UpdateOptionContractValidator(IDateTimeProvider clock)
    {
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.Contract).NotNull().SetValidator(new OptionContractInputValidator(clock));
    }
}

/// <summary>
/// Closes one of the signed-in user's open options that expired worthless: one exit fill for the whole open position at 0
/// with no fees, reason Expired, dated 4:00 PM New York on the expiration date, or at the last fill's time if that is
/// later. Refused before the expiration date.
/// Needs no quantity, so it works the same while amounts are hidden. Returns the fill's id.
/// </summary>
public sealed record CloseAsExpiredCommand(Guid Id, uint Version) : IRequest<Guid>;

public sealed class CloseAsExpiredValidator : AbstractValidator<CloseAsExpiredCommand>
{
    public CloseAsExpiredValidator() => RuleFor(c => c.Id).NotEmpty();
}

public sealed class CloseAsExpiredHandler(ICurrentUser currentUser, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<CloseAsExpiredCommand, Guid>
{
    public async Task<Guid> Handle(CloseAsExpiredCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.Id, request.Version, cancellationToken).ConfigureAwait(false);
        var fill = TradeRules.Domain(() => trade.CloseAsExpired(clock.UtcNow), amountsHidden: true);
        await trades.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return fill.Id;
    }
}

public sealed class UpdateOptionContractHandler(ICurrentUser currentUser, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<UpdateOptionContractCommand, Unit>
{
    public async Task<Unit> Handle(UpdateOptionContractCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.Id, request.Version, cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var changed = TradeRules.Domain(() => trade.EditContract(request.Contract.ToContract(now), now), amountsHidden: true);
        return await TradeLoad.SaveIfAsync(trades, changed, cancellationToken).ConfigureAwait(false);
    }
}
