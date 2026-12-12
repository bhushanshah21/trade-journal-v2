using System.Reflection;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;

namespace TradeJournal.Application.Authorization;

/// <summary>
/// Every request requires a signed-in user unless marked <see cref="AllowAnonymousRequestAttribute"/>,
/// and every <see cref="RequiresRoleAttribute"/> must be satisfied. Fails with <see cref="ForbiddenException"/>
/// before validation or the handler run.
/// </summary>
/// <remarks>
/// Claims (cookie or circuit) only say who the caller is. Whether the account still exists, is not locked,
/// and still holds the required roles is read from the store through <see cref="IUserAccessReader"/> on every
/// request, so a demotion or a lock applies to the very next command.
/// </remarks>
public sealed class AuthorizationBehavior<TRequest, TResponse>(ICurrentUser currentUser, IUserAccessReader accessReader)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerContinuation<TResponse> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        var type = typeof(TRequest);

        if (!type.IsDefined(typeof(AllowAnonymousRequestAttribute), inherit: true))
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId)
            {
                throw new ForbiddenException("You must be signed in.");
            }

            var access = await accessReader.GetAsync(userId, cancellationToken).ConfigureAwait(false);
            if (access is null || access.IsLockedOut)
            {
                throw new ForbiddenException("Your account is locked or no longer exists.");
            }

            foreach (var requirement in type.GetCustomAttributes<RequiresRoleAttribute>(inherit: true))
            {
                // Both must agree: the claim (who signed in as what) and the store (what they are now).
                if (!currentUser.IsInRole(requirement.Role) || !access.Roles.Contains(requirement.Role, StringComparer.Ordinal))
                {
                    throw new ForbiddenException($"Only users in the {requirement.Role} role can do that.");
                }
            }
        }

        return await next().ConfigureAwait(false);
    }
}
