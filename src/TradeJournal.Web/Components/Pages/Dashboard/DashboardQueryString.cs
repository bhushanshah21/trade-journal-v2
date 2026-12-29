using Microsoft.AspNetCore.WebUtilities;
using TradeJournal.Application.Journal;
using TradeJournal.Domain.Dashboard;
using TradeJournal.Domain.Trades;
using TradeJournal.Web.Components.Pages.Journal;

namespace TradeJournal.Web.Components.Pages.Dashboard;

/// <summary>
/// Reads and writes the dashboard's period and portfolio in its URL, and builds its links to the stats page and the trades grid.
/// Values that don't parse are ignored, and the defaults aren't written, so the plain home address stays plain.
/// </summary>
public static class DashboardQueryString
{
    public const string BasePath = "/";
    public const string Period = "period";
    public const string Portfolio = JournalFilterQueryString.Portfolio;

    /// <summary>The selection in an absolute URL.</summary>
    public static DashboardSelection Parse(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        var query = QueryHelpers.ParseQuery(new System.Uri(uri).Query);
        var period = query.TryGetValue(Period, out var periods)
            ? Enum.GetValues<DashboardPeriod>()
                .Where(p => string.Equals(Name(p), periods[0], StringComparison.OrdinalIgnoreCase))
                .Select(p => (DashboardPeriod?)p)
                .FirstOrDefault()
            : null;
        Guid? portfolio = query.TryGetValue(Portfolio, out var ids) && Guid.TryParse(ids[0], out var id) && id != Guid.Empty ? id : null;
        return new DashboardSelection(period ?? DashboardSelection.Default.Period, portfolio);
    }

    /// <summary>The dashboard's address for a selection, for example <c>/?period=week&amp;portfolio=…</c>.</summary>
    public static string Uri(DashboardSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var parts = new List<string>();
        if (selection.Period != DashboardSelection.Default.Period)
        {
            parts.Add($"{Period}={Name(selection.Period)}");
        }

        if (selection.PortfolioId is { } id)
        {
            parts.Add($"{Portfolio}={id}");
        }

        return parts.Count == 0 ? BasePath : $"{BasePath}?{string.Join('&', parts)}";
    }

    /// <summary>A page filtered to the trades closed between two local days, in one portfolio or all.</summary>
    public static string ClosedUri(string path, DateOnly? from, DateOnly? to, Guid? portfolioId) =>
        JournalFilterQueryString.Uri(
            path, JournalFilterModel.Empty with { PortfolioId = portfolioId, DateBasis = JournalDateBasis.Closed, From = from, To = to });

    /// <summary>The trades grid filtered to open trades, in one portfolio or all.</summary>
    public static string OpenTradesUri(Guid? portfolioId) =>
        JournalFilterQueryString.Uri("/trades", JournalFilterModel.Empty with { PortfolioId = portfolioId, Status = TradeStatus.Open });

    /// <summary>The period in the URL, for example <c>week</c>.</summary>
    public static string Name(DashboardPeriod period) => period == DashboardPeriod.AllTime ? "all" : period.ToString().ToLowerInvariant();
}
