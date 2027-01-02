using MudBlazor;
using MudBlazor.Utilities;
using TradeJournal.Web.Components.Layout;

namespace TradeJournal.Web.Tests.Restyle;

/// <summary>ui-restyle criterion 3: WCAG contrast of the light and dark palettes.</summary>
public sealed class AppThemeContrastTests
{
    public static TheoryData<string> Modes => new() { "light", "dark" };

    private static Palette PaletteFor(string mode) => mode == "dark" ? AppTheme.Dark : AppTheme.Light;

    [Theory]
    [MemberData(nameof(Modes))]
    public void Text_colours_are_at_least_4_5_to_1_on_background_and_surface(string mode)
    {
        var p = PaletteFor(mode);
        var texts = new Dictionary<string, MudColor>
        {
            ["text primary"] = p.TextPrimary,
            ["text secondary"] = p.TextSecondary,
            ["primary"] = p.Primary,
            ["profit"] = p.Success,
            ["loss"] = p.Error,
            ["warning"] = p.Warning,
            ["info"] = p.Info,
        };

        foreach (var (name, colour) in texts)
        {
            foreach (var (backName, back) in new[] { ("background", p.Background), ("surface", p.Surface), ("raised surface", p.TableHover) })
            {
                Contrast.Ratio(colour, back).Should().BeGreaterThanOrEqualTo(4.5, $"{name} on {backName} in {mode} mode");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Filled_buttons_and_chips_keep_their_text_readable(string mode)
    {
        var p = PaletteFor(mode);
        var fills = new[]
        {
            ("primary", p.Primary, p.PrimaryContrastText),
            ("secondary", p.Secondary, p.SecondaryContrastText),
            ("success", p.Success, p.SuccessContrastText),
            ("error", p.Error, p.ErrorContrastText),
            ("warning", p.Warning, p.WarningContrastText),
            ("info", p.Info, p.InfoContrastText),
        };

        foreach (var (name, fill, text) in fills)
        {
            Contrast.Ratio(text, fill).Should().BeGreaterThanOrEqualTo(4.5, $"text on a filled {name} in {mode} mode");
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Input_borders_and_the_focus_ring_are_at_least_3_to_1(string mode)
    {
        var p = PaletteFor(mode);
        foreach (var (backName, back) in new[] { ("background", p.Background), ("surface", p.Surface) })
        {
            Contrast.Ratio(p.LinesInputs, back).Should().BeGreaterThanOrEqualTo(3.0, $"input and chip borders on {backName} in {mode} mode");
            Contrast.Ratio(p.Primary, back).Should().BeGreaterThanOrEqualTo(3.0, $"the focus ring on {backName} in {mode} mode");
        }
    }

    [Fact]
    public void Secondary_is_no_longer_purple()
    {
        foreach (var p in new Palette[] { AppTheme.Light, AppTheme.Dark })
        {
            var c = p.Secondary;
            // Slate: red and blue within a small range of each other and green, never a violet hue.
            Math.Abs(c.R - c.G).Should().BeLessThan(40);
            (c.B - c.R).Should().BeLessThan(50);
        }
    }

    [Fact]
    public void The_theme_uses_inter_and_sentence_case_buttons()
    {
        AppTheme.Theme.Typography.Default.FontFamily![0].Should().Be("Inter Variable");
        AppTheme.Theme.Typography.Button.TextTransform.Should().Be("none");
        AppTheme.Theme.Typography.Default.FontSize.Should().Be("0.875rem");
    }
}

/// <summary>WCAG 2.1 relative luminance and contrast ratio.</summary>
internal static class Contrast
{
    public static double Ratio(MudColor a, MudColor b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(MudColor c) => (0.2126 * Channel(c.R)) + (0.7152 * Channel(c.G)) + (0.0722 * Channel(c.B));

    private static double Channel(byte v)
    {
        var s = v / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}
