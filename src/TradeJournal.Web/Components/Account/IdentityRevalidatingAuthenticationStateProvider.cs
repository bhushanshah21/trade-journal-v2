using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using TradeJournal.Infrastructure.Identity;

namespace TradeJournal.Web.Components.Account;

/// <summary>
/// Re-checks a connected circuit's user every minute: a changed security stamp (admin lock, password change),
/// an admin lock, or roles that differ from the circuit's claims sign the circuit out, so the UI catches up.
/// Identity's automatic lockout after wrong passwords does not sign a circuit out. See <see cref="SessionValidator"/>.
/// Commands and queries don't wait for this: the Application pipeline checks the database on every request.
/// </summary>
internal sealed class IdentityRevalidatingAuthenticationStateProvider(
    ILoggerFactory loggerFactory,
    IServiceScopeFactory scopeFactory)
    : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
    protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(1);

    protected override async Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SessionValidator>().IsValidAsync(authenticationState.User);
    }
}
