using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TradeJournal.Infrastructure.Identity;

namespace TradeJournal.Web.Components.Account;

/// <summary>
/// Sign-in, registration, sign-out and password change run on HTTP endpoints (they set cookies), not in the
/// circuit. The auditing sign-in manager records Login, Logout and LoginFailed with the request's IP and correlation id.
/// </summary>
public static class AccountEndpoints
{
    public const string LoginPath = "/account/login";

    public static IEndpointConventionBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/account");

        group.MapPost("/login", async Task<RedirectHttpResult> (
            [FromForm] string? email,
            [FromForm] string? password,
            [FromForm] string? returnUrl,
            SignInManager<AppUser> signInManager) =>
        {
            var result = await signInManager.PasswordSignInAsync(email ?? string.Empty, password ?? string.Empty, isPersistent: false, lockoutOnFailure: true);
            if (result.Succeeded)
            {
                return TypedResults.LocalRedirect(SafeReturnUrl(returnUrl));
            }

            var error = result.IsLockedOut ? "locked" : "invalid";
            return TypedResults.LocalRedirect($"{LoginPath}?error={error}&returnUrl={Uri.EscapeDataString(SafeReturnUrl(returnUrl))}");
        }).AllowAnonymous();

        group.MapPost("/register", async Task<RedirectHttpResult> (
            [FromForm] string? email,
            [FromForm] string? password,
            [FromForm] string? confirmPassword,
            AccountService accounts,
            SignInManager<AppUser> signInManager) =>
        {
            if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
            {
                return RegisterError(["The passwords don't match."]);
            }

            var result = await accounts.RegisterAsync(email ?? string.Empty, password ?? string.Empty);
            if (!result.Succeeded || result.User is null)
            {
                return RegisterError(result.Errors);
            }

            await ((AuditingSignInManager)signInManager).SignInNewUserAsync(result.User);
            return TypedResults.LocalRedirect("/");
        }).AllowAnonymous();

        group.MapPost("/logout", async Task<RedirectHttpResult> (SignInManager<AppUser> signInManager) =>
        {
            await signInManager.SignOutAsync();
            return TypedResults.LocalRedirect($"{LoginPath}?loggedOut=1");
        }).AllowAnonymous();

        group.MapPost("/manage/password", async Task<RedirectHttpResult> (
            HttpContext context,
            [FromForm] string? currentPassword,
            [FromForm] string? newPassword,
            [FromForm] string? confirmPassword,
            UserManager<AppUser> userManager,
            AccountService accounts,
            SignInManager<AppUser> signInManager) =>
        {
            var user = await userManager.GetUserAsync(context.User);
            if (user is null)
            {
                return TypedResults.LocalRedirect(LoginPath);
            }

            if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
            {
                return ManageResult(["The new passwords don't match."]);
            }

            var result = await accounts.ChangePasswordAsync(user, currentPassword ?? string.Empty, newPassword ?? string.Empty);
            if (!result.Succeeded)
            {
                return ManageResult(result.Errors);
            }

            await signInManager.RefreshSignInAsync(user);
            return TypedResults.LocalRedirect("/account/manage?changed=1");
        });

        return group;
    }

    /// <summary>Only local paths are allowed, to prevent open redirects.</summary>
    public static string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl)
        && returnUrl.StartsWith('/')
        && !returnUrl.StartsWith("//", StringComparison.Ordinal)
        && !returnUrl.StartsWith("/\\", StringComparison.Ordinal)
        && !returnUrl.StartsWith("/account/", StringComparison.OrdinalIgnoreCase)
            ? returnUrl
            : "/";

    private static RedirectHttpResult RegisterError(IEnumerable<string> errors) =>
        TypedResults.LocalRedirect("/account/register?error=" + Uri.EscapeDataString(string.Join("|", errors)));

    private static RedirectHttpResult ManageResult(IEnumerable<string> errors) =>
        TypedResults.LocalRedirect("/account/manage?error=" + Uri.EscapeDataString(string.Join("|", errors)));
}
