using TradeJournal.Domain.Dashboard;

namespace TradeJournal.Web.Components.Pages.Dashboard;

/// <summary>What the dashboard shows: a period, and one portfolio or (null) all of them.</summary>
public sealed record DashboardSelection(DashboardPeriod Period, Guid? PortfolioId)
{
    /// <summary>This month, all portfolios.</summary>
    public static readonly DashboardSelection Default = new(DashboardPeriod.Month, null);
}
