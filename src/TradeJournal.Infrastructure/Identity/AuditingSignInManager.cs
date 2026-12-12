using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradeJournal.Domain.Auditing;
using TradeJournal.Infrastructure.Auditing;

namespace TradeJournal.Infrastructure.Identity;

/// <summary>
/// SignInManager that audits every password sign-in (success or failure) and every sign-out.
/// Sign-in runs on HTTP endpoints, so the request's IP and correlation id are recorded.
/// </summary>
public sealed class AuditingSignInManager(
    UserManager<AppUser> userManager,
    IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<AppUser> claimsFactory,
    IOptions<IdentityOptions> optionsAccessor,
    ILogger<SignInManager<AppUser>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<AppUser> confirmation,
    IAuthEventAuditor auditor)
    : SignInManager<AppUser>(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
{
    public override async Task<SignInResult> PasswordSignInAsync(string userName, string password, bool isPersistent, bool lockoutOnFailure)
    {
        var user = await UserManager.FindByNameAsync(userName).ConfigureAwait(false)
            ?? await UserManager.FindByEmailAsync(userName).ConfigureAwait(false);

        if (user is null)
        {
            await auditor.RecordAsync(AuditAction.LoginFailed, null, userName, "UnknownUser").ConfigureAwait(false);
            return SignInResult.Failed;
        }

        var result = await base.PasswordSignInAsync(user, password, isPersistent, lockoutOnFailure).ConfigureAwait(false);
        if (result.Succeeded)
        {
            await auditor.RecordAsync(AuditAction.Login, user.Id, user.Email ?? userName, null).ConfigureAwait(false);
        }
        else
        {
            var reason = result.IsLockedOut ? "LockedOut"
                : result.IsNotAllowed ? "NotAllowed"
                : result.RequiresTwoFactor ? "RequiresTwoFactor"
                : "InvalidPassword";
            await auditor.RecordAsync(AuditAction.LoginFailed, user.Id, userName, reason).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Signs in a user who has just registered and audits it as a Login.</summary>
    public async Task SignInNewUserAsync(AppUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        await SignInAsync(user, isPersistent: false).ConfigureAwait(false);
        await auditor.RecordAsync(AuditAction.Login, user.Id, user.Email, "Registration").ConfigureAwait(false);
    }

    public override async Task SignOutAsync()
    {
        var principal = Context.User;
        var wasSignedIn = principal.Identity?.IsAuthenticated == true;
        var userId = Guid.TryParse(UserManager.GetUserId(principal), out var id) ? id : (Guid?)null;
        var userName = principal.Identity?.Name;

        await base.SignOutAsync().ConfigureAwait(false);

        if (wasSignedIn)
        {
            await auditor.RecordAsync(AuditAction.Logout, userId, userName, null).ConfigureAwait(false);
        }
    }
}
