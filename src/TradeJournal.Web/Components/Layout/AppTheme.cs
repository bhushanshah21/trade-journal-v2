using MudBlazor;

namespace TradeJournal.Web.Components.Layout;

/// <summary>
/// The app's look: a clean data dashboard in slate neutrals with one trust blue accent, green for profit and red for loss
/// (docs/plans/ui-restyle.md). Components read these through MudBlazor's <c>--mud-palette-*</c> CSS variables, never as raw hex.
/// </summary>
public static class AppTheme
{
    /// <summary>The one font, self-hosted from <c>wwwroot/fonts</c>, with system fallbacks.</summary>
    public static readonly string[] FontFamily = ["Inter Variable", "Inter", "system-ui", "-apple-system", "Segoe UI", "Helvetica Neue", "Arial", "sans-serif"];

    public static PaletteLight Light { get; } = new()
    {
        Black = "#020617",
        White = "#FFFFFF",
        Primary = "#2563EB",
        PrimaryContrastText = "#FFFFFF",
        Secondary = "#475569",
        SecondaryContrastText = "#FFFFFF",
        Tertiary = "#0369A1",
        TertiaryContrastText = "#FFFFFF",
        Info = "#0369A1",
        InfoContrastText = "#FFFFFF",
        Success = "#15803D",
        SuccessContrastText = "#FFFFFF",
        Warning = "#B45309",
        WarningContrastText = "#FFFFFF",
        Error = "#C81E1E",
        ErrorContrastText = "#FFFFFF",
        Dark = "#1E293B",
        DarkContrastText = "#FFFFFF",
        TextPrimary = "#0F172A",
        TextSecondary = "#475569",
        TextDisabled = "#94A3B8",
        ActionDefault = "#475569",
        ActionDisabled = "#94A3B8",
        ActionDisabledBackground = "#E2E8F0",
        Background = "#F8FAFC",
        BackgroundGray = "#F1F5F9",
        Surface = "#FFFFFF",
        DrawerBackground = "#FFFFFF",
        DrawerText = "#334155",
        DrawerIcon = "#475569",
        AppbarBackground = "#FFFFFF",
        AppbarText = "#0F172A",
        LinesDefault = "#E2E8F0",
        LinesInputs = "#7C8AA0",
        TableLines = "#E2E8F0",
        TableStriped = "#F8FAFC",
        TableHover = "#F1F5F9",
        Divider = "#E2E8F0",
        DividerLight = "#F1F5F9",
        Skeleton = "#E2E8F0",
        GrayDefault = "#64748B",
        GrayLight = "#CBD5E1",
        GrayLighter = "#F1F5F9",
        GrayDark = "#475569",
        GrayDarker = "#334155",
        OverlayDark = "rgba(15,23,42,0.5)",
        HoverOpacity = 0.06,
    };

    public static PaletteDark Dark { get; } = new()
    {
        Black = "#020617",
        White = "#FFFFFF",
        Primary = "#60A5FA",
        PrimaryContrastText = "#020617",
        Secondary = "#94A3B8",
        SecondaryContrastText = "#020617",
        Tertiary = "#38BDF8",
        TertiaryContrastText = "#020617",
        Info = "#38BDF8",
        InfoContrastText = "#020617",
        Success = "#22C55E",
        SuccessContrastText = "#020617",
        Warning = "#FBBF24",
        WarningContrastText = "#020617",
        Error = "#F87171",
        ErrorContrastText = "#020617",
        Dark = "#1A1E2F",
        DarkContrastText = "#F8FAFC",
        TextPrimary = "#F8FAFC",
        TextSecondary = "#94A3B8",
        TextDisabled = "#64748B",
        ActionDefault = "#94A3B8",
        ActionDisabled = "#475569",
        ActionDisabledBackground = "#1E293B",
        Background = "#020617",
        BackgroundGray = "#0B1020",
        Surface = "#0E1223",
        DrawerBackground = "#0E1223",
        DrawerText = "#CBD5E1",
        DrawerIcon = "#94A3B8",
        AppbarBackground = "#0E1223",
        AppbarText = "#F8FAFC",
        LinesDefault = "#1E293B",
        LinesInputs = "#64748B",
        TableLines = "#1E293B",
        TableStriped = "#111629",
        TableHover = "#1A1E2F",
        Divider = "#1E293B",
        DividerLight = "#151A2C",
        Skeleton = "#1E293B",
        GrayDefault = "#64748B",
        GrayLight = "#334155",
        GrayLighter = "#1A1E2F",
        GrayDark = "#94A3B8",
        GrayDarker = "#CBD5E1",
        OverlayDark = "rgba(2,6,23,0.7)",
        HoverOpacity = 0.08,
    };

    public static MudTheme Theme { get; } = new()
    {
        PaletteLight = Light,
        PaletteDark = Dark,
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "8px",
            DrawerWidthLeft = "248px",
            DrawerMiniWidthLeft = "64px",
            AppbarHeight = "56px",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = FontFamily, FontSize = "0.875rem", FontWeight = "400", LineHeight = "1.5", LetterSpacing = "normal" },
            H1 = new H1Typography { FontFamily = FontFamily, FontSize = "2.25rem", FontWeight = "600", LineHeight = "1.2", LetterSpacing = "-0.02em" },
            H2 = new H2Typography { FontFamily = FontFamily, FontSize = "1.875rem", FontWeight = "600", LineHeight = "1.25", LetterSpacing = "-0.02em" },
            H3 = new H3Typography { FontFamily = FontFamily, FontSize = "1.75rem", FontWeight = "600", LineHeight = "1.25", LetterSpacing = "-0.01em" },
            H4 = new H4Typography { FontFamily = FontFamily, FontSize = "1.5rem", FontWeight = "600", LineHeight = "1.3", LetterSpacing = "-0.01em" },
            H5 = new H5Typography { FontFamily = FontFamily, FontSize = "1.25rem", FontWeight = "600", LineHeight = "1.35", LetterSpacing = "normal" },
            H6 = new H6Typography { FontFamily = FontFamily, FontSize = "1rem", FontWeight = "600", LineHeight = "1.4", LetterSpacing = "normal" },
            Subtitle1 = new Subtitle1Typography { FontFamily = FontFamily, FontSize = "0.9375rem", FontWeight = "500", LineHeight = "1.45", LetterSpacing = "normal" },
            Subtitle2 = new Subtitle2Typography { FontFamily = FontFamily, FontSize = "0.8125rem", FontWeight = "500", LineHeight = "1.45", LetterSpacing = "normal" },
            Body1 = new Body1Typography { FontFamily = FontFamily, FontSize = "0.875rem", FontWeight = "400", LineHeight = "1.5", LetterSpacing = "normal" },
            Body2 = new Body2Typography { FontFamily = FontFamily, FontSize = "0.8125rem", FontWeight = "400", LineHeight = "1.5", LetterSpacing = "normal" },
            Button = new ButtonTypography { FontFamily = FontFamily, FontSize = "0.875rem", FontWeight = "500", LineHeight = "1.5", LetterSpacing = "normal", TextTransform = "none" },
            Caption = new CaptionTypography { FontFamily = FontFamily, FontSize = "0.75rem", FontWeight = "400", LineHeight = "1.45", LetterSpacing = "normal" },
            Overline = new OverlineTypography { FontFamily = FontFamily, FontSize = "0.75rem", FontWeight = "500", LineHeight = "1.5", LetterSpacing = "0.02em", TextTransform = "none" },
        },
    };
}
