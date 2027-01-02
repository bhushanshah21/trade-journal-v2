namespace TradeJournal.Web.Components.Shared.Ui;

/// <summary>The colour a figure is shown in: profit green, loss red, warning amber, or the default text colour.</summary>
public enum Tone
{
    Neutral,
    Profit,
    Loss,
    Warning,
}

/// <summary>A link in a page header's breadcrumb; the last item is the page itself and has no link.</summary>
public sealed record Crumb(string Text, string? Href = null);
