using Microsoft.AspNetCore.Identity;
using TradeJournal.Domain.Users;

namespace TradeJournal.Infrastructure.Identity;

public sealed record AccountResult(bool Succeeded, IReadOnlyList<string> Errors, AppUser? User = null)
{
    public static AccountResult Failed(IEnumerable<string> errors) => new(false, errors.ToList());
}

/// <summary>Self-service account operations used by the HTTP account endpoints.</summary>
public sealed class AccountService(UserManager<AppUser> userManager)
{
    /// <summary>Open registration: the new account gets only the User role. Audited by the interceptor.</summary>
    public async Task<AccountResult> RegisterAsync(string email, string password)
    {
        email = email?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(email) || !email.Contains('@', StringComparison.Ordinal))
        {
            return AccountResult.Failed(["Enter a valid email address."]);
        }

        var user = new AppUser { UserName = email, Email = email };
        var created = await userManager.CreateAsync(user, password ?? string.Empty).ConfigureAwait(false);
        if (!created.Succeeded)
        {
            return AccountResult.Failed(created.Errors.Select(e => e.Description));
        }

        var role = await userManager.AddToRoleAsync(user, Roles.User).ConfigureAwait(false);
        return role.Succeeded ? new AccountResult(true, [], user) : AccountResult.Failed(role.Errors.Select(e => e.Description));
    }

    public async Task<AccountResult> ChangePasswordAsync(AppUser user, string currentPassword, string newPassword)
    {
        var result = await userManager.ChangePasswordAsync(user, currentPassword ?? string.Empty, newPassword ?? string.Empty).ConfigureAwait(false);
        return result.Succeeded ? new AccountResult(true, [], user) : AccountResult.Failed(result.Errors.Select(e => e.Description));
    }
}
