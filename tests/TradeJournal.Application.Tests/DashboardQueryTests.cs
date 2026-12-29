using TradeJournal.Application.Dashboard;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Domain.Dashboard;
using TradeJournal.Domain.Journal;

namespace TradeJournal.Application.Tests;

/// <summary>Dashboard plan task 5: ownership, scope, one load, time zones and validation (criteria 2, 3, 16, 17, 18, 24 and 25).</summary>
public sealed class DashboardQueryTests
{
    /// <summary>Tuesday 15 December 2026.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);

    private readonly Guid _me = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();

    private AppHarness App(FakeCurrentUser? user = null)
    {
        var app = new AppHarness(user ?? FakeCurrentUser.User(_me));
        app.Clock.UtcNow = Now;
        return app;
    }

    private static GetMyDashboardQuery Query(Guid? portfolioId = null, DashboardPeriod period = DashboardPeriod.Month, string? zone = "UTC") =>
        new(period, portfolioId, zone);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Criterion_18_nobody_sees_another_users_data_and_admins_are_no_exception(bool admin)
    {
        var app = App(admin ? FakeCurrentUser.Admin(_me) : null);
        var mine = app.Portfolios.Seed(_me, "Mine");
        var theirs = app.Portfolios.Seed(_other, "Theirs");
        app.Trades.Seed(DashboardTrades.Closed(_me, mine.Id, Now.AddDays(-1), 110m, "AAPL"));
        app.Trades.Seed(DashboardTrades.Closed(_other, theirs.Id, Now.AddDays(-1), 150m, "SECRET", setup: "Their setup"));
        app.Trades.Seed(DashboardTrades.Open(_other, theirs.Id, Now.AddDays(-1), "SECRET", stop: null));

        var dashboard = await app.Dispatcher.Send(Query());

        dashboard.Portfolios.Select(p => p.Name).Should().Equal("Mine");
        dashboard.Headline.Trades.Should().Be(1);
        dashboard.RecentlyClosed.Select(t => t.DisplayName).Should().Equal("AAPL");
        dashboard.OpenPositions.Should().BeEmpty();
        dashboard.TopSetups.Should().BeEmpty();
        dashboard.Attention.Should().ContainSingle().Which.Items.Should().OnlyContain(i => i.DisplayName == "AAPL");
    }

    [Fact]
    public async Task Criterion_17_another_users_a_deleted_and_an_unknown_portfolio_are_not_found_and_load_no_trades()
    {
        var app = App();
        app.Portfolios.Seed(_me);
        var theirs = app.Portfolios.Seed(_other, "Theirs");
        var deleted = app.Portfolios.Seed(_me, "Old", deleted: true);

        foreach (var id in new[] { theirs.Id, deleted.Id, Guid.NewGuid() })
        {
            await FluentActions.Awaiting(() => app.Dispatcher.Send(Query(id))).Should().ThrowAsync<NotFoundException>();
        }

        app.Trades.JournalLoads.Should().Be(0);
    }

    [Fact]
    public async Task Anonymous_callers_are_refused()
    {
        var app = App(FakeCurrentUser.Anonymous);

        await FluentActions.Awaiting(() => app.Dispatcher.Send(Query())).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Criterion_16_one_portfolio_narrows_every_section()
    {
        var app = App();
        var main = app.Portfolios.Seed(_me, "Main");
        var euro = app.Portfolios.Seed(_me, "Euro", currency: "EUR");
        app.Trades.Seed(DashboardTrades.Closed(_me, main.Id, Now.AddDays(-1), 110m, "AAPL", "ORB"));
        app.Trades.Seed(DashboardTrades.Closed(_me, euro.Id, Now.AddDays(-2), 110m, "SAP", "Gap"));
        app.Trades.Seed(DashboardTrades.Open(_me, main.Id, Now.AddDays(-1), "MSFT", stop: null));
        app.Trades.Seed(DashboardTrades.Open(_me, euro.Id, Now.AddDays(-1), "BMW"));

        var dashboard = await app.Dispatcher.Send(Query(euro.Id));

        dashboard.Portfolios.Select(p => p.Name).Should().Equal("Euro");
        dashboard.Totals.PeriodNetPnl.Select(a => a.CurrencyCode).Should().Equal("EUR");
        dashboard.OpenPositions.Select(o => o.DisplayName).Should().Equal("BMW");
        dashboard.Attention.Select(g => g.Kind).Should().Equal(AttentionKind.NotReviewed);
        dashboard.RCurve.Should().ContainSingle();
        dashboard.RecentlyClosed.Select(t => t.DisplayName).Should().Equal("SAP");
        dashboard.TopSetups.Select(s => s.Label).Should().Equal("Gap");
    }

    [Fact]
    public async Task Criterion_25_the_trades_are_loaded_once()
    {
        var app = App();
        for (var i = 0; i < 3; i++)
        {
            var portfolio = app.Portfolios.Seed(_me, $"P{i}");
            app.Trades.Seed(DashboardTrades.Closed(_me, portfolio.Id, Now.AddDays(-1), 110m));
        }

        await app.Dispatcher.Send(Query());

        app.Trades.JournalLoads.Should().Be(1);
    }

    [Theory]
    [InlineData("America/New_York", 0, "2026-12-01T05:00:00Z")]
    [InlineData("UTC", 1, "2026-12-01T00:00:00Z")]
    [InlineData("Not/A_Zone", 1, "2026-12-01T00:00:00Z")]
    [InlineData(null, 1, "2026-12-01T00:00:00Z")]
    public async Task Criterion_2_the_period_uses_the_callers_time_zone_or_utc(string? zone, int trades, string from)
    {
        var app = App();
        var portfolio = app.Portfolios.Seed(_me);

        // Closes at 02:00 UTC on 1 December: still November in New York.
        app.Trades.Seed(DashboardTrades.Closed(_me, portfolio.Id, new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero), 110m));

        var dashboard = await app.Dispatcher.Send(Query(zone: zone));

        dashboard.Headline.Trades.Should().Be(trades);
        dashboard.FromUtc.Should().Be(DateTimeOffset.Parse(from, System.Globalization.CultureInfo.InvariantCulture));
        dashboard.From.Should().Be(new DateOnly(2026, 12, 1));
        dashboard.To.Should().Be(new DateOnly(2026, 12, 31));
    }

    [Fact]
    public async Task Criteria_3_and_24_the_headline_matches_the_stats_page_for_the_same_dates()
    {
        var app = App();
        var portfolio = app.Portfolios.Seed(_me);
        decimal[] exits = [120m, 110m, 100m, 95m, 85m];
        for (var i = 0; i < exits.Length; i++)
        {
            app.Trades.Seed(DashboardTrades.Closed(_me, portfolio.Id, Now.AddDays(-i - 1), exits[i]));
        }

        app.Trades.Seed(DashboardTrades.Closed(_me, portfolio.Id, Now.AddMonths(-1), 200m));

        var dashboard = await app.Dispatcher.Send(Query());
        var stats = await app.Dispatcher.Send(new GetMyJournalStatsQuery(
            new JournalFilter(DateBasis: JournalDateBasis.Closed, FromUtc: dashboard.FromUtc, ToUtc: dashboard.ToUtc), "UTC"));

        dashboard.Headline.Trades.Should().Be(5);
        dashboard.Headline.Should().BeEquivalentTo(new { stats.Trades, stats.WinRate, stats.TotalR, stats.ExpectancyR });
        dashboard.Headline.NetPnl.Should().Equal(stats.CurrencyTotals.Select(c => new CurrencyAmount(c.CurrencyCode, c.NetPnl!.Value)));
        dashboard.Headline.ProfitFactors.Should().ContainSingle().Which.ProfitFactor.Should().Be(stats.ProfitFactor);
        dashboard.RCurve.Should().Equal(stats.RCurve);
        dashboard.CurrencyCurves.Should().ContainSingle().Which.Curve.Should().Equal(stats.CurrencyTotals[0].Curve);
    }

    [Fact]
    public async Task An_unknown_period_or_an_overlong_time_zone_is_refused()
    {
        var app = App();

        await FluentActions.Awaiting(() => app.Dispatcher.Send(Query(period: (DashboardPeriod)99))).Should().ThrowAsync<RequestValidationException>();
        await FluentActions.Awaiting(() => app.Dispatcher.Send(Query(zone: new string('x', 101)))).Should().ThrowAsync<RequestValidationException>();
    }

    [Fact]
    public async Task Without_portfolios_the_dashboard_is_empty()
    {
        var dashboard = await App().Dispatcher.Send(Query());

        dashboard.Portfolios.Should().BeEmpty();
        dashboard.Headline.Trades.Should().Be(0);
        dashboard.CurrentStreak.Should().Be(new CurrentStreakDto(null, 0));
    }
}
