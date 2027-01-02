using System.Text;
using MudBlazor;

namespace TradeJournal.Web.Components.Layout;

/// <summary>
/// The theme's CSS variables for one mode, built the way <see cref="MudThemeProvider"/> builds them. The statically rendered
/// sign-in pages can't switch the provider's mode, so they carry both palettes in CSS and pick one with
/// <c>html[data-theme]</c> (set from the browser's saved choice) or the device's colour scheme.
/// </summary>
internal sealed class ThemeCss : MudThemeProvider
{
    private ThemeCss(MudTheme theme, bool dark)
    {
        Theme = theme;
        IsDarkMode = dark;
    }

    /// <summary>The <c>--mud-*</c> declarations for the light or dark palette, without a selector.</summary>
    public static string Variables(MudTheme theme, bool dark)
    {
        var builder = new StringBuilder();
        new ThemeCss(theme, dark).GenerateTheme(builder);
        return builder.ToString();
    }
}
