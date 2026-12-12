using FluentValidation;
using TradeJournal.Application.Authorization;
using TradeJournal.Application.Messaging;
using TradeJournal.Domain.Settings;
using TradeJournal.Domain.Users;

namespace TradeJournal.Application.Settings;

/// <summary>Admin only: sets how many target rows a trade can have (1 to 10). Lowering it doesn't change existing trades.</summary>
[RequiresRole(Roles.Admin)]
public sealed record SetTradeTargetCountCommand(int Count) : IRequest<Unit>;

public sealed class SetTradeTargetCountValidator : AbstractValidator<SetTradeTargetCountCommand>
{
    public SetTradeTargetCountValidator()
    {
        RuleFor(c => c.Count)
            .InclusiveBetween(TradeTargetCount.Min, TradeTargetCount.Max)
            .WithMessage($"The number of trade targets must be between {TradeTargetCount.Min} and {TradeTargetCount.Max}.");
    }
}

public sealed class SetTradeTargetCountHandler(IAppSettingsRepository settings) : IRequestHandler<SetTradeTargetCountCommand, Unit>
{
    public async Task<Unit> Handle(SetTradeTargetCountCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var count = TradeTargetCount.Create(request.Count);
        await settings.SetValueAsync(AppSettingKeys.TradeTargetCount, count.ToStoredValue(), cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

/// <summary>Any signed-in user: the current number of trade targets.</summary>
public sealed record GetTradeTargetCountQuery : IRequest<int>;

public sealed class GetTradeTargetCountHandler(IAppSettingsRepository settings) : IRequestHandler<GetTradeTargetCountQuery, int>
{
    public async Task<int> Handle(GetTradeTargetCountQuery request, CancellationToken cancellationToken)
    {
        var stored = await settings.GetValueAsync(AppSettingKeys.TradeTargetCount, cancellationToken).ConfigureAwait(false);
        return TradeTargetCount.FromStoredValue(stored).Value;
    }
}
