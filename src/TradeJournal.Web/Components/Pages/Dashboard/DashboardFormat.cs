using System.Globalization;
using TradeJournal.Application.Dashboard;
using TradeJournal.Domain.Dashboard;
using TradeJournal.Domain.Journal;
using TradeJournal.Web.Components.Pages.Trades;

namespace TradeJournal.Web.Components.Pages.Dashboard;

/// <summary>The dashboard's own wording. Figures use the journal's and the trades' formats.</summary>
public static class DashboardFormat
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string PeriodName(DashboardPeriod period) => period switch
    {
        DashboardPeriod.Today => "Today",
        DashboardPeriod.Week => "This week",
        DashboardPeriod.Month => "This month",
        DashboardPeriod.Quarter => "This quarter",
        DashboardPeriod.Year => "This year",
        _ => "All time",
    };

    /// <summary>The period's days without repeating what they share, for example "1 to 31 December 2026".</summary>
    public static string Days(DateOnly? from, DateOnly? to)
    {
        if (from is not { } first || to is not { } last)
        {
            return PeriodName(DashboardPeriod.AllTime);
        }

        var end = last.ToString("d MMMM yyyy", Invariant);
        if (first == last)
        {
            return end;
        }

        var startFormat = first.Year != last.Year ? "d MMMM yyyy" : first.Month != last.Month ? "d MMMM" : "%d";
        return $"{first.ToString(startFormat, Invariant)} to {end}";
    }

    /// <summary>For example "3 wins", "1 loss" or "No streak".</summary>
    public static string Streak(CurrentStreakDto streak)
    {
        ArgumentNullException.ThrowIfNull(streak);
        return (streak.Outcome, streak.Length) switch
        {
            (TradeOutcome.Win, 1) => "1 win",
            (TradeOutcome.Win, var n) => $"{n.ToString(Invariant)} wins",
            (TradeOutcome.Loss, 1) => "1 loss",
            (TradeOutcome.Loss, var n) => $"{n.ToString(Invariant)} losses",
            _ => "No streak",
        };
    }

    public static string Attention(AttentionKind kind) => kind switch
    {
        AttentionKind.NoStop => "No stop",
        AttentionKind.PastExpiration => "Past expiration",
        AttentionKind.ExpiringSoon => "Expiring within 7 days",
        _ => "Not reviewed yet",
    };

    /// <summary>For example "1 open trade has no stop".</summary>
    public static string WithoutStop(int count) =>
        count == 1 ? "1 open trade has no stop" : $"{count.ToString(Invariant)} open trades have no stop";

    /// <summary>An open trade's risk to its stop: a %, "Risk free" or "No stop".</summary>
    public static string OpenRisk(OpenPositionDto position)
    {
        ArgumentNullException.ThrowIfNull(position);
        return !position.HasStop ? TradeFormat.NoStop : position.RiskFree ? "Risk free" : TradeFormat.Percent(position.OpenRiskPercent);
    }

    /// <summary>For example "Expires today", "Expires in 7 days" or "Expired 1 day ago".</summary>
    public static string DaysLeft(int days) => days switch
    {
        0 => "Expires today",
        1 => "Expires in 1 day",
        > 1 => $"Expires in {days.ToString(Invariant)} days",
        -1 => "Expired 1 day ago",
        _ => $"Expired {(-days).ToString(Invariant)} days ago",
    };
}
