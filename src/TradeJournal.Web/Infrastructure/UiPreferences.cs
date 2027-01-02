using Microsoft.JSInterop;

namespace TradeJournal.Web.Infrastructure;

/// <summary>How the user wants the app to look: light, dark, or whatever the device is set to.</summary>
public enum ThemeMode
{
    Device,
    Light,
    Dark,
}

/// <summary>The display choices saved in this browser: the theme and whether the sidebar is collapsed to icons.</summary>
/// <param name="Mode">The theme choice; <see cref="ThemeMode.Device"/> when none is saved.</param>
/// <param name="Dark">Whether the page is dark now (for Device, what the device asks for).</param>
/// <param name="NavCollapsed">Whether the sidebar was left collapsed; null when the user never chose.</param>
public sealed record UiState(ThemeMode Mode, bool Dark, bool? NavCollapsed)
{
    public static UiState Default { get; } = new(ThemeMode.Device, false, null);
}

/// <summary>
/// Reads and saves the display choices in the browser's local storage (wwwroot/app.js). They are not user data the server
/// knows about: nothing here calls the server, stores a setting or writes an audit row (docs/plans/ui-restyle.md).
/// </summary>
public sealed class UiPreferences(IJSRuntime js)
{
    public async Task<UiState> LoadAsync()
    {
        try
        {
            var state = await js.InvokeAsync<JsUiState?>("tradeJournal.ui.state");
            return state is null ? UiState.Default : new UiState(Parse(state.Mode), state.Dark, state.NavCollapsed);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException)
        {
            return UiState.Default;
        }
    }

    public Task SetThemeAsync(ThemeMode mode, bool dark) => TryAsync("tradeJournal.ui.setTheme", Name(mode), dark);

    /// <summary>Keeps the page's own colour scheme in step when the device switches between light and dark.</summary>
    public Task ApplyAsync(ThemeMode mode, bool dark) => TryAsync("tradeJournal.ui.apply", Name(mode), dark);

    public Task SetNavCollapsedAsync(bool collapsed) => TryAsync("tradeJournal.ui.setNavCollapsed", collapsed);

    public static string Name(ThemeMode mode) => mode switch
    {
        ThemeMode.Light => "light",
        ThemeMode.Dark => "dark",
        _ => "device",
    };

    private static ThemeMode Parse(string? mode) => mode switch
    {
        "light" => ThemeMode.Light,
        "dark" => ThemeMode.Dark,
        _ => ThemeMode.Device,
    };

    private async Task TryAsync(string identifier, params object?[] args)
    {
        try
        {
            await js.InvokeVoidAsync(identifier, args);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException or JSDisconnectedException)
        {
            // The choice still applies to the page; it just isn't remembered.
        }
    }

    internal sealed record JsUiState(string? Mode, bool Dark, bool? NavCollapsed);
}

/// <summary>
/// Whether the signed-in user's dollar amounts are hidden, for the "Amounts hidden" chip in the top bar. The layout loads it
/// once; the Settings page updates it when the user switches the setting, so the chip follows without a reload.
/// </summary>
public sealed class ShellState
{
    public bool? AmountsHidden { get; private set; }

    public event Action? Changed;

    public void SetAmountsHidden(bool hidden)
    {
        if (AmountsHidden == hidden)
        {
            return;
        }

        AmountsHidden = hidden;
        Changed?.Invoke();
    }
}
