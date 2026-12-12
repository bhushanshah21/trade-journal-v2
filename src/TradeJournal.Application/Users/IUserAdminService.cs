namespace TradeJournal.Application.Users;

public sealed record UserSummaryDto(Guid Id, string Email, IReadOnlyList<string> Roles, bool IsLockedOut);

/// <summary>User and role administration, implemented over ASP.NET Core Identity in Infrastructure.</summary>
public interface IUserAdminService
{
    Task<IReadOnlyList<UserSummaryDto>> ListUsersAsync(CancellationToken cancellationToken);

    Task<UserSummaryDto?> FindUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<int> CountUsersInRoleAsync(string role, CancellationToken cancellationToken);

    Task AddToRoleAsync(Guid userId, string role, CancellationToken cancellationToken);

    Task RemoveFromRoleAsync(Guid userId, string role, CancellationToken cancellationToken);

    /// <summary>
    /// Removes <paramref name="role"/> from the user unless that would leave no user in the role. The count and the
    /// removal are atomic: concurrent calls for the same role are serialized, so two admins demoting each other at
    /// the same time can't leave zero admins.
    /// </summary>
    /// <returns><c>false</c> (and nothing changes) when the user is the last one in the role.</returns>
    Task<bool> RemoveFromRoleUnlessLastAsync(Guid userId, string role, CancellationToken cancellationToken);

    Task LockAsync(Guid userId, CancellationToken cancellationToken);

    Task UnlockAsync(Guid userId, CancellationToken cancellationToken);
}
