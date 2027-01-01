using MudBlazor;

namespace TradeJournal.Web.Components.Shared;

/// <summary>Asks a yes/cancel question with <see cref="ConfirmDialog"/>.</summary>
public static class ConfirmDialogExtensions
{
    /// <summary>True when the user pressed the yes button; a destructive question shows it in the error colour.</summary>
    public static async Task<bool> ConfirmAsync(this IDialogService dialogs, string title, string message, string yesText, bool destructive = true, string cancelText = "Cancel")
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        var parameters = new DialogParameters<ConfirmDialog>
        {
            { d => d.Message, message },
            { d => d.YesText, yesText },
            { d => d.CancelText, cancelText },
            { d => d.Destructive, destructive },
        };
        var dialog = await dialogs.ShowAsync<ConfirmDialog>(title, parameters, new DialogOptions { MaxWidth = MaxWidth.ExtraSmall, FullWidth = true, CloseOnEscapeKey = true });
        var result = await dialog.Result;
        return result is { Canceled: false };
    }
}
