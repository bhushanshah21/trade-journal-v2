using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;

namespace TradeJournal.Application.Preferences;

public sealed record UserPreferencesDto(bool HideDollarAmounts);

/// <summary>The signed-in user's own preferences. There is no way to read another user's.</summary>
public sealed record GetMyPreferencesQuery : IRequest<UserPreferencesDto>;

public sealed class GetMyPreferencesHandler(ICurrentUser currentUser, IUserPreferencesRepository preferences)
    : IRequestHandler<GetMyPreferencesQuery, UserPreferencesDto>
{
    public async Task<UserPreferencesDto> Handle(GetMyPreferencesQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new ForbiddenException("You must be signed in.");
        var hide = await preferences.GetHideDollarAmountsAsync(userId, cancellationToken).ConfigureAwait(false);
        return new UserPreferencesDto(hide);
    }
}

/// <summary>Sets "hide dollar amounts" for the signed-in user only.</summary>
public sealed record SetHideDollarAmountsCommand(bool Hide) : IRequest<Unit>;

public sealed class SetHideDollarAmountsHandler(ICurrentUser currentUser, IUserPreferencesRepository preferences)
    : IRequestHandler<SetHideDollarAmountsCommand, Unit>
{
    public async Task<Unit> Handle(SetHideDollarAmountsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = currentUser.UserId ?? throw new ForbiddenException("You must be signed in.");
        await preferences.SetHideDollarAmountsAsync(userId, request.Hide, cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}
