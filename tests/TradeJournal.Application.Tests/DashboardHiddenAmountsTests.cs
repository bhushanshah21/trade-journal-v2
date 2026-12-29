using System.Collections;
using System.Reflection;
using TradeJournal.Application.Dashboard;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Domain.Dashboard;

namespace TradeJournal.Application.Tests;

/// <summary>
/// Dashboard plan task 4 (criterion 22): walks every decimal in <see cref="DashboardDto"/>. With hide-$ on, only %, R and
/// ratios may be left, so a money field added later without hiding fails here.
/// </summary>
public sealed class DashboardHiddenAmountsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);

    /// <summary>The decimals that aren't money, by property name. A curve's points are judged by the curve they are on.</summary>
    private static readonly HashSet<string> NotMoney =
    [
        "WinRate", "PeriodWinRate", "ProfitFactor",
        "AllTimeReturnPercent", "PeriodReturnPercent", "ExposurePercent", "OpenRiskPercent", "PnlPercent", "AccountPercent",
        "TotalR", "PeriodTotalR", "AverageR", "ExpectancyR", "RMultiple",
    ];

    private readonly Guid _me = Guid.NewGuid();

    [Fact]
    public async Task With_amounts_hidden_no_money_figure_is_sent_and_the_rest_still_is()
    {
        var dashboard = await DashboardAsync(hide: true);

        Money(dashboard, nameof(DashboardDto)).Should().BeEmpty("with hide-$ on, every money figure must be null or empty, but these carry a value");

        dashboard.AmountsHidden.Should().BeTrue();
        dashboard.Headline.Should().BeEquivalentTo(new { Trades = 3, NetPnl = Array.Empty<object>() });
        dashboard.Headline.WinRate.Should().NotBeNull();
        dashboard.Headline.TotalR.Should().NotBeNull();
        dashboard.Headline.ExpectancyR.Should().NotBeNull();
        dashboard.Headline.ProfitFactors.Select(p => p.CurrencyCode).Should().Equal("EUR", "USD");
        dashboard.Portfolios.Should().HaveCount(2).And.OnlyContain(p =>
            p.AllTimeReturnPercent != null && p.PeriodReturnPercent != null && p.ExposurePercent != null && p.OpenRiskPercent != null);
        dashboard.OpenPositions.Should().ContainSingle().Which.Should().Match<OpenPositionDto>(o => o.ExposurePercent != null && o.OpenRiskPercent != null);
        dashboard.RCurve.Should().HaveCount(3);
        dashboard.CurrencyCurves.Should().BeEmpty();
        dashboard.RecentlyClosed.Should().HaveCount(3).And.OnlyContain(c => c.RMultiple != null && c.PnlPercent != null);
        dashboard.TopSetups.Should().ContainSingle().Which.TotalR.Should().NotBeNull();
        dashboard.CurrentStreak.Length.Should().Be(1);
    }

    [Fact]
    public async Task With_amounts_shown_the_same_walk_finds_every_money_figure()
    {
        // Proves the walk above looks at the money fields: with hiding off they all carry values.
        var found = Money(await DashboardAsync(hide: false), nameof(DashboardDto)).ToList();

        foreach (var field in new[]
        {
            ".Headline.NetPnl[0].Amount", ".Totals.PeriodNetPnl[1].Amount", ".Portfolios[0].StartingBalance", ".Portfolios[0].Balance",
            ".Portfolios[0].AllTimeNetPnl", ".Portfolios[0].PeriodNetPnl", ".Portfolios[0].OpenRisk", ".OpenPositions[0].RealisedNetPnl",
            ".CurrencyCurves[0].Curve[0].Value", ".RecentlyClosed[0].NetPnl", ".TopSetups[0].NetPnl[0].Amount",
        })
        {
            found.Should().Contain(nameof(DashboardDto) + field);
        }
    }

    [Fact]
    public void Exposure_in_money_is_never_part_of_the_dto() =>
        typeof(DashboardDto).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(DashboardDto).Namespace && t.Name.EndsWith("Dto", StringComparison.Ordinal))
            .SelectMany(t => t.GetProperties())
            .Where(p => p.Name.Contains("Exposure", StringComparison.Ordinal))
            .Should().NotBeEmpty().And.OnlyContain(p => p.Name == "ExposurePercent");

    private async Task<DashboardDto> DashboardAsync(bool hide)
    {
        var app = new AppHarness(FakeCurrentUser.User(_me));
        app.Clock.UtcNow = Now;
        app.Preferences.Hide[_me] = hide;
        var usd = app.Portfolios.Seed(_me, "US account", 25_000m, "USD").Id;
        var eur = app.Portfolios.Seed(_me, "EU account", 10_000m, "EUR").Id;
        app.Trades.Seed(DashboardTrades.Closed(_me, usd, Now.AddDays(-4), 120m, setup: "ORB"));
        app.Trades.Seed(DashboardTrades.Closed(_me, usd, Now.AddDays(-3), 95m, setup: "ORB"));
        app.Trades.Seed(DashboardTrades.Closed(_me, eur, Now.AddDays(-2), 110m));
        app.Trades.Seed(DashboardTrades.Open(_me, eur, Now.AddDays(-1)));
        return await app.Dispatcher.Send(new GetMyDashboardQuery(DashboardPeriod.Month, null, "UTC"));
    }

    /// <summary>The paths of the decimals that are set and aren't on the visible list.</summary>
    private static IEnumerable<string> Money(object? value, string path)
    {
        switch (value)
        {
            case null or string or bool or int or long or Guid or DateTimeOffset or DateOnly or TimeSpan or Enum:
                return [];
            case decimal:
                var name = path[(path.LastIndexOf('.') + 1)..];
                return NotMoney.Contains(name) || path.Contains(".RCurve[", StringComparison.Ordinal) ? [] : [path];
            case IEnumerable items:
                return items.Cast<object?>().SelectMany((item, i) => Money(item, $"{path}[{i}]"));
            default:
                return value.GetType()
                    .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.GetIndexParameters().Length == 0)
                    .SelectMany(p => Money(p.GetValue(value), $"{path}.{p.Name}"));
        }
    }
}
