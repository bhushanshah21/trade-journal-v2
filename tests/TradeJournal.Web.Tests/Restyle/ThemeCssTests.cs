using TradeJournal.Web.Components.Layout;

namespace TradeJournal.Web.Tests.Restyle;

/// <summary>ui-restyle criterion 2: the static sign-in pages carry both palettes.</summary>
public sealed class ThemeCssTests
{
    [Fact]
    public void Light_and_dark_variables_use_each_palette()
    {
        var light = ThemeCss.Variables(AppTheme.Theme, dark: false);
        var dark = ThemeCss.Variables(AppTheme.Theme, dark: true);

        light.Should().Contain("--mud-palette-background: rgba(248,250,252,1)").And.Contain("--mud-palette-surface: rgba(255,255,255,1)");
        dark.Should().Contain("--mud-palette-background: rgba(2,6,23,1)").And.Contain("--mud-palette-surface: rgba(14,18,35,1)");
        light.Should().Contain("Inter Variable");
    }
}
