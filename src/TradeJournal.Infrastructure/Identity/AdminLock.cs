namespace TradeJournal.Infrastructure.Identity;

/// <summary>
/// Tells an admin lock apart from Identity's automatic lockout. An admin lock (<see cref="UserAdminService.LockAsync"/>)
/// sets the lockout end to <see cref="DateTimeOffset.MaxValue"/> and rotates the security stamp: it ends sessions and
/// refuses commands. The automatic lockout after too many wrong passwords sets a short, finite end: it only refuses new
/// sign-ins on the form, so an anonymous caller can't use it to throw a signed-in user out.
/// </summary>
public static class AdminLock
{
    /// <summary>The lockout end an admin lock writes.</summary>
    public static readonly DateTimeOffset Until = DateTimeOffset.MaxValue;

    // The database may round the stored value (PostgreSQL keeps microseconds), so compare against a threshold that no
    // automatic lockout can reach rather than for exact equality.
    private static readonly DateTimeOffset Threshold = new(9999, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Whether the stored lockout values mean the account was locked by an admin.</summary>
    public static bool IsActive(bool lockoutEnabled, DateTimeOffset? lockoutEnd) =>
        lockoutEnabled && lockoutEnd is { } end && end >= Threshold;

    /// <summary>Whether <paramref name="user"/> was locked by an admin.</summary>
    public static bool IsActive(AppUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return IsActive(user.LockoutEnabled, user.LockoutEnd);
    }
}
