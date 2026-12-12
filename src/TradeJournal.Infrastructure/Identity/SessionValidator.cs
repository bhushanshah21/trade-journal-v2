using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace TradeJournal.Infrastructure.Identity;

/// <summary>
/// Decides whether a live session (a connected circuit) may continue: the user must still exist, must not be
/// locked by an admin, must carry the current security stamp and must hold exactly the roles in its claims.
/// Identity's automatic lockout after wrong passwords does not end a session; it only refuses new sign-ins.
/// </summary>
public sealed class SessionValidator(UserManager<AppUser> userManager, IOptions<IdentityOptions> options)
{
    public async Task<bool> IsValidAsync(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);

        var user = await userManager.GetUserAsync(principal).ConfigureAwait(false);
        if (user is null || AdminLock.IsActive(user))
        {
            return false;
        }

        if (userManager.SupportsUserSecurityStamp)
        {
            var principalStamp = principal.FindFirstValue(options.Value.ClaimsIdentity.SecurityStampClaimType);
            if (principalStamp != await userManager.GetSecurityStampAsync(user).ConfigureAwait(false))
            {
                return false;
            }
        }

        var roleClaimType = options.Value.ClaimsIdentity.RoleClaimType;
        var claimed = principal.FindAll(roleClaimType).Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
        var stored = await userManager.GetRolesAsync(user).ConfigureAwait(false);
        return claimed.SetEquals(stored);
    }
}
