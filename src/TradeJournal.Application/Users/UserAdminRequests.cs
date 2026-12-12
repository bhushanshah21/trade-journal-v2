using FluentValidation;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Authorization;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Domain.Users;

namespace TradeJournal.Application.Users;

[RequiresRole(Roles.Admin)]
public sealed record ListUsersQuery : IRequest<IReadOnlyList<UserSummaryDto>>;

public sealed class ListUsersHandler(IUserAdminService users) : IRequestHandler<ListUsersQuery, IReadOnlyList<UserSummaryDto>>
{
    public Task<IReadOnlyList<UserSummaryDto>> Handle(ListUsersQuery request, CancellationToken cancellationToken) =>
        users.ListUsersAsync(cancellationToken);
}

[RequiresRole(Roles.Admin)]
public sealed record AddUserToRoleCommand(Guid UserId, string Role) : IRequest<Unit>;

[RequiresRole(Roles.Admin)]
public sealed record RemoveUserFromRoleCommand(Guid UserId, string Role) : IRequest<Unit>;

[RequiresRole(Roles.Admin)]
public sealed record LockUserCommand(Guid UserId) : IRequest<Unit>;

[RequiresRole(Roles.Admin)]
public sealed record UnlockUserCommand(Guid UserId) : IRequest<Unit>;

public sealed class AddUserToRoleValidator : AbstractValidator<AddUserToRoleCommand>
{
    public AddUserToRoleValidator()
    {
        RuleFor(c => c.UserId).NotEmpty();
        RuleFor(c => c.Role).Must(r => Roles.All.Contains(r)).WithMessage("Unknown role.");
    }
}

public sealed class RemoveUserFromRoleValidator : AbstractValidator<RemoveUserFromRoleCommand>
{
    public RemoveUserFromRoleValidator()
    {
        RuleFor(c => c.UserId).NotEmpty();
        RuleFor(c => c.Role).Must(r => Roles.All.Contains(r)).WithMessage("Unknown role.");
    }
}

public sealed class LockUserValidator : AbstractValidator<LockUserCommand>
{
    public LockUserValidator() => RuleFor(c => c.UserId).NotEmpty();
}

public sealed class UnlockUserValidator : AbstractValidator<UnlockUserCommand>
{
    public UnlockUserValidator() => RuleFor(c => c.UserId).NotEmpty();
}

public sealed class AddUserToRoleHandler(IUserAdminService users) : IRequestHandler<AddUserToRoleCommand, Unit>
{
    public async Task<Unit> Handle(AddUserToRoleCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await users.FindUserAsync(request.UserId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("User not found.");

        if (!user.Roles.Contains(request.Role, StringComparer.Ordinal))
        {
            await users.AddToRoleAsync(request.UserId, request.Role, cancellationToken).ConfigureAwait(false);
        }

        return Unit.Value;
    }
}

public sealed class RemoveUserFromRoleHandler(IUserAdminService users, ICurrentUser currentUser) : IRequestHandler<RemoveUserFromRoleCommand, Unit>
{
    public async Task<Unit> Handle(RemoveUserFromRoleCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await users.FindUserAsync(request.UserId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("User not found.");

        if (!user.Roles.Contains(request.Role, StringComparer.Ordinal))
        {
            return Unit.Value;
        }

        if (request.Role == Roles.Admin)
        {
            if (request.UserId == currentUser.UserId)
            {
                throw new BusinessRuleException("You can't remove your own Admin role.");
            }

            // Count and removal happen atomically in the store, so concurrent demotions can't leave zero admins.
            if (!await users.RemoveFromRoleUnlessLastAsync(request.UserId, Roles.Admin, cancellationToken).ConfigureAwait(false))
            {
                throw new BusinessRuleException("The last admin can't be demoted.");
            }

            return Unit.Value;
        }

        await users.RemoveFromRoleAsync(request.UserId, request.Role, cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

public sealed class LockUserHandler(IUserAdminService users, ICurrentUser currentUser) : IRequestHandler<LockUserCommand, Unit>
{
    public async Task<Unit> Handle(LockUserCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.UserId == currentUser.UserId)
        {
            throw new BusinessRuleException("You can't lock your own account.");
        }

        _ = await users.FindUserAsync(request.UserId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("User not found.");
        await users.LockAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

public sealed class UnlockUserHandler(IUserAdminService users) : IRequestHandler<UnlockUserCommand, Unit>
{
    public async Task<Unit> Handle(UnlockUserCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = await users.FindUserAsync(request.UserId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("User not found.");
        await users.UnlockAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}
