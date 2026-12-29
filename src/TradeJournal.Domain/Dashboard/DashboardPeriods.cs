namespace TradeJournal.Domain.Dashboard;

/// <summary>
/// Turns a <see cref="DashboardPeriod"/> into the user's calendar days and into a UTC range. Weeks start on Monday and quarters
/// are calendar quarters. All time has no days and no range.
/// </summary>
public static class DashboardPeriods
{
    /// <summary>The first and last local calendar day of the period that holds <paramref name="nowUtc"/>.</summary>
    public static (DateOnly? From, DateOnly? To) Days(DashboardPeriod period, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, zone).DateTime);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        return period switch
        {
            DashboardPeriod.Today => (today, today),
            DashboardPeriod.Week => (monday, monday.AddDays(6)),
            DashboardPeriod.Month => Months(new DateOnly(today.Year, today.Month, 1), 1),
            DashboardPeriod.Quarter => Months(new DateOnly(today.Year, ((today.Month - 1) / 3 * 3) + 1, 1), 3),
            DashboardPeriod.Year => Months(new DateOnly(today.Year, 1, 1), 12),
            DashboardPeriod.AllTime => (null, null),
            _ => throw new ArgumentOutOfRangeException(nameof(period), period, "Unknown period."),
        };
    }

    /// <summary>
    /// The first and last tick of the period's local days, in UTC. Each end uses its own offset, so a period that crosses a
    /// daylight saving change still starts and ends at local midnight. The date filters of the other pages use the same rule.
    /// </summary>
    public static (DateTimeOffset? FromUtc, DateTimeOffset? ToUtc) Range(DashboardPeriod period, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        var (from, to) = Days(period, nowUtc, zone);
        return (
            from is { } first ? ToUtc(first.ToDateTime(TimeOnly.MinValue), zone) : null,
            to is { } last ? ToUtc(last.ToDateTime(TimeOnly.MaxValue), zone) : null);
    }

    private static (DateOnly? From, DateOnly? To) Months(DateOnly first, int count) => (first, first.AddMonths(count).AddDays(-1));

    private static DateTimeOffset ToUtc(DateTime local, TimeZoneInfo zone) => new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
}
