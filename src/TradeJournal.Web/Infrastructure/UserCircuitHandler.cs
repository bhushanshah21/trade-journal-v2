using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using TradeJournal.Infrastructure.Services;

namespace TradeJournal.Web.Infrastructure;

/// <summary>
/// Blazor Server keeps one DI scope per circuit, so the circuit's <see cref="CurrentUserContext"/> is filled
/// from the circuit's authentication state (and kept in sync when it changes), with one correlation id per circuit.
/// </summary>
public sealed class UserCircuitHandler(
    AuthenticationStateProvider authenticationStateProvider,
    CurrentUserContext currentUser,
    IHttpContextAccessor httpContextAccessor) : CircuitHandler, IDisposable
{
    private string? _ipAddress;
    private bool _subscribed;

    public override async Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        _ipAddress = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
        var state = await authenticationStateProvider.GetAuthenticationStateAsync();
        currentUser.Set(state.User, _ipAddress, CurrentUserContext.NewCorrelationId());

        if (!_subscribed)
        {
            authenticationStateProvider.AuthenticationStateChanged += OnAuthenticationStateChanged;
            _subscribed = true;
        }
    }

    public void Dispose()
    {
        if (_subscribed)
        {
            authenticationStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;
            _subscribed = false;
        }
    }

    private async void OnAuthenticationStateChanged(Task<AuthenticationState> task)
    {
        try
        {
            var state = await task;
            currentUser.Set(state.User, _ipAddress, currentUser.CorrelationId);
        }
        catch (InvalidOperationException)
        {
            currentUser.Set(null, _ipAddress, currentUser.CorrelationId);
        }
    }
}
