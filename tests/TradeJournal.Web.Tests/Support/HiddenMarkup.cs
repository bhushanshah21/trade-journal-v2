using System.Text.RegularExpressions;

namespace TradeJournal.Web.Tests.Support;

/// <summary>
/// Rendered markup holds random GUIDs (MudBlazor element ids, Blazor element references, trade ids in links). A hidden
/// number made only of hex digits, such as 4817, can turn up inside one by chance, so checks that a hidden number is
/// absent from the markup look at it with the GUIDs taken out.
/// </summary>
internal static partial class HiddenMarkup
{
    public static string WithoutGuids(string markup) => GuidPattern().Replace(markup, "<guid>");

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();
}
