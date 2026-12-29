using System.Globalization;
using TradeJournal.Domain.Dashboard;

namespace TradeJournal.Domain.Tests;

/// <summary>Dashboard plan task 2: calendar periods across time zones and daylight saving changes (criteria 2 and 4).</summary>
public sealed class DashboardPeriodsTests
{
    private const string NewYork = "America/New_York";
    private const string London = "Europe/London";

    private static DateTimeOffset Utc(string value) => DateTimeOffset.Parse(value + "Z", CultureInfo.InvariantCulture);

    [Theory]
    // Criterion 2: New York moves its clocks forward on 2026-03-08, so March and the quarter start at -5 and end at -4.
    [InlineData(NewYork, "2026-03-10T15:00", DashboardPeriod.Today, "2026-03-10", "2026-03-10", "2026-03-10T04:00", "2026-03-11T04:00")]
    [InlineData(NewYork, "2026-03-10T15:00", DashboardPeriod.Week, "2026-03-09", "2026-03-15", "2026-03-09T04:00", "2026-03-16T04:00")]
    [InlineData(NewYork, "2026-03-10T15:00", DashboardPeriod.Month, "2026-03-01", "2026-03-31", "2026-03-01T05:00", "2026-04-01T04:00")]
    [InlineData(NewYork, "2026-03-10T15:00", DashboardPeriod.Quarter, "2026-01-01", "2026-03-31", "2026-01-01T05:00", "2026-04-01T04:00")]
    [InlineData(NewYork, "2026-03-10T15:00", DashboardPeriod.Year, "2026-01-01", "2026-12-31", "2026-01-01T05:00", "2027-01-01T05:00")]
    // The two days the clocks change in New York: 23 and 25 hours long.
    [InlineData(NewYork, "2026-03-08T15:00", DashboardPeriod.Today, "2026-03-08", "2026-03-08", "2026-03-08T05:00", "2026-03-09T04:00")]
    [InlineData(NewYork, "2026-11-01T15:00", DashboardPeriod.Today, "2026-11-01", "2026-11-01", "2026-11-01T04:00", "2026-11-02T05:00")]
    // And in London, 29 March and 25 October.
    [InlineData(London, "2026-03-29T12:00", DashboardPeriod.Week, "2026-03-23", "2026-03-29", "2026-03-23T00:00", "2026-03-29T23:00")]
    [InlineData(London, "2026-10-25T12:00", DashboardPeriod.Today, "2026-10-25", "2026-10-25", "2026-10-24T23:00", "2026-10-26T00:00")]
    [InlineData(London, "2026-10-25T12:00", DashboardPeriod.Quarter, "2026-10-01", "2026-12-31", "2026-09-30T23:00", "2027-01-01T00:00")]
    // Weeks run Monday to Sunday, and may cross a year.
    [InlineData("UTC", "2027-01-03T23:59", DashboardPeriod.Week, "2026-12-28", "2027-01-03", "2026-12-28T00:00", "2027-01-04T00:00")]
    [InlineData("UTC", "2027-01-04T00:00", DashboardPeriod.Week, "2027-01-04", "2027-01-10", "2027-01-04T00:00", "2027-01-11T00:00")]
    // The local day decides, not the UTC one: still 31 March and 31 December in New York.
    [InlineData(NewYork, "2026-04-01T03:59", DashboardPeriod.Quarter, "2026-01-01", "2026-03-31", "2026-01-01T05:00", "2026-04-01T04:00")]
    [InlineData(NewYork, "2026-04-01T04:00", DashboardPeriod.Quarter, "2026-04-01", "2026-06-30", "2026-04-01T04:00", "2026-07-01T04:00")]
    [InlineData(NewYork, "2027-01-01T04:59", DashboardPeriod.Year, "2026-01-01", "2026-12-31", "2026-01-01T05:00", "2027-01-01T05:00")]
    [InlineData("UTC", "2028-02-10T00:00", DashboardPeriod.Month, "2028-02-01", "2028-02-29", "2028-02-01T00:00", "2028-03-01T00:00")]
    public void A_period_runs_from_local_midnight_to_the_last_tick_before_local_midnight(
        string zoneId, string now, DashboardPeriod period, string firstDay, string lastDay, string startUtc, string nextStartUtc)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);

        DashboardPeriods.Days(period, Utc(now), zone).Should().Be(
            ((DateOnly?)DateOnly.Parse(firstDay, CultureInfo.InvariantCulture), (DateOnly?)DateOnly.Parse(lastDay, CultureInfo.InvariantCulture)));
        DashboardPeriods.Range(period, Utc(now), zone).Should().Be(((DateTimeOffset?)Utc(startUtc), (DateTimeOffset?)Utc(nextStartUtc).AddTicks(-1)));
    }

    [Fact]
    public void All_time_has_no_days_and_no_range()
    {
        DashboardPeriods.Days(DashboardPeriod.AllTime, TradeBuilder.Now, TimeZoneInfo.Utc).Should().Be(((DateOnly?)null, (DateOnly?)null));
        DashboardPeriods.Range(DashboardPeriod.AllTime, TradeBuilder.Now, TimeZoneInfo.Utc).Should().Be(((DateTimeOffset?)null, (DateTimeOffset?)null));
    }

    [Fact]
    public void An_unknown_period_is_refused() =>
        FluentActions.Invoking(() => DashboardPeriods.Days((DashboardPeriod)99, TradeBuilder.Now, TimeZoneInfo.Utc)).Should().Throw<ArgumentOutOfRangeException>();
}
