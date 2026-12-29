namespace TradeJournal.Domain.Dashboard;

/// <summary>The calendar period the dashboard's results cover, in the user's time zone.</summary>
public enum DashboardPeriod
{
    Today,
    Week,
    Month,
    Quarter,
    Year,
    AllTime,
}
