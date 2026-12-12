namespace TradeJournal.Application.Abstractions;

/// <summary>A user's current access as stored, not as remembered by their sign-in cookie or circuit.</summary>
/// <param name="IsLockedOut">
/// The account was locked by an admin and must not act. Identity's automatic lockout after wrong passwords is not
/// reported here: it only refuses new sign-ins, so an anonymous caller can't use it to block a signed-in user.
/// </param>
/// <param name="Roles">The roles the account holds right now.</param>
public sealed record UserAccess(bool IsLockedOut, IReadOnlyCollection<string> Roles);

/// <summary>
/// Reads a user's live roles and admin-lock state from the store. Used by the authorization pipeline so a
/// demoted admin or a locked user is refused at once, even while their cookie or circuit still carries old claims.
/// </summary>
public interface IUserAccessReader
{
    /// <summary>The user's current access, or <c>null</c> when the account no longer exists.</summary>
    Task<UserAccess?> GetAsync(Guid userId, CancellationToken cancellationToken);
}
