using Bunit.TestDoubles;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Journal;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>Plan task 15: the stats page and the home page summary (criteria 13 to 20 and 26 in the UI).</summary>
public sealed class StatsPagesTests : WebTestContext
{
    private static readonly DateTimeOffset T0 = JournalTrades.T0;

    public StatsPagesTests()
        : base(Roles.User)
    {
    }

    private BunitNavigationManager Nav => Services.GetRequiredService<BunitNavigationManager>();

    [Fact]
    public void Criteria_13_and_14_the_headline_figures_for_five_closed_trades()
    {
        SeedFiveTrades();
        Nav.NavigateTo("/stats");

        var cut = Render<Stats>();

        cut.WaitForAssertion(() => Text(cut, "stat-trades").Should().Be("5"));
        Text(cut, "stat-outcomes").Should().Be("2 / 2 / 1");
        Text(cut, "stat-win-rate").Should().Be("40.00%");
        Text(cut, "stat-net-pnl").Should().Be("USD +100.00");
        Text(cut, "stat-profit-factor").Should().Be("1.50");
        Text(cut, "stat-average-r").Should().Be("0.20R");
        Text(cut, "stat-median-r").Should().Be("0.00R");
        Text(cut, "stat-total-r").Should().Be("+1.00R");
        Text(cut, "stat-expectancy").Should().Be("+0.20R");
        Text(cut, "stat-win-streak").Should().Be("2");
        Text(cut, "stat-loss-streak").Should().Be("2");
        Text(cut, "stat-max-drawdown").Should().Be("2.00R");
        cut.FindAll("[data-testid=chart-r-curve] svg").Should().NotBeEmpty();
        cut.FindAll("[data-testid=chart-money-curve]").Should().ContainSingle();
        cut.FindAll("[data-testid=breakdown-pnl-header]").Should().NotBeEmpty();
        cut.Find("[data-testid=filter-dates-closed]").ClassList.Should().Contain("mud-toggle-item-selected", "stats filter by close date by default");
    }

    [Fact]
    public void Criterion_15_the_r_distribution_buckets()
    {
        var portfolio = Portfolios.Seed(UserId);
        var i = 0;
        foreach (var r in new[] { -2.5m, -2m, -1m, -0.3m, 0m, 1m, 2.9m, 3m })
        {
            // Stop at 95 with 100 shares risks 500, so an exit of 100 + 5R gives R.
            Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, $"T{i}", 100m + (5m * r), at: T0.AddDays(-i++)));
        }

        var cut = Render<Stats>();

        // The counts show once, in the bar labels (ui-fixes 5).
        cut.WaitForAssertion(() => BucketLabels(cut).Should().HaveCount(7));
        BucketLabels(cut).Select(l => l[(l.LastIndexOf('(') + 1)..^1]).Should().Equal("1", "1", "2", "1", "1", "1", "1");
        cut.FindAll("[data-testid=r-bucket]").Should().BeEmpty();
        cut.FindAll("[data-testid=chart-r-distribution] svg").Should().NotBeEmpty();
    }

    [Fact]
    public void Criteria_16_and_17_trades_without_a_stop_and_open_and_planned_trades_are_counted_and_named()
    {
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 90m, stop: null));
        Trades.Seed(JournalTrades.Open(UserId, portfolio.Id, "TSLA"));
        Trades.Seed(JournalTrades.Planned(UserId, portfolio.Id, "NVDA"));

        var cut = Render<Stats>();

        cut.WaitForAssertion(() => Text(cut, "stat-trades").Should().Be("2"));
        Text(cut, "stat-win-rate").Should().Be("50.00%");
        Text(cut, "stat-trades-with-r").Should().Be("1 of 2");
        Text(cut, "stat-total-r").Should().Be("+2.00R");
        Text(cut, "stats-left-out").Should().Contain("1 open trade and 1 planned trade were left out")
            .And.Contain("1 closed trade had no stop and is left out of the R figures.");
    }

    [Fact]
    public void Criterion_18_money_and_profit_factor_show_per_currency_and_account_percent_per_portfolio()
    {
        var usd = Portfolios.Seed(UserId, "Main", 10_000m, "USD");
        var eur = Portfolios.Seed(UserId, "Euro", 20_000m, "EUR");
        Trades.Seed(JournalTrades.Closed(UserId, usd.Id, "AAPL", 110m));
        Trades.Seed(JournalTrades.Closed(UserId, usd.Id, "MSFT", 95m, at: T0.AddDays(-1)));
        Trades.Seed(JournalTrades.Closed(UserId, eur.Id, "SAP", 120m));

        var cut = Render<Stats>();

        cut.WaitForAssertion(() => Text(cut, "stat-trades").Should().Be("3"));
        Text(cut, "stat-net-pnl").Should().Be("EUR 2,000.00; USD 500.00");
        Text(cut, "stat-profit-factor").Should().Be("EUR No losses; USD 2.00");
        Text(cut, "stat-win-rate").Should().Be("66.67%");
        Text(cut, "stat-account-percent").Should().Be("By portfolio, below");
        cut.FindAll("[data-testid=currency-code]").Select(e => e.TextContent).Should().Equal("EUR", "USD");
        var portfolios = cut.FindAll("[data-testid=breakdown-portfolio] [data-testid=breakdown-row]");
        portfolios.Select(r => (r.QuerySelector("[data-testid=breakdown-label]")!.TextContent, r.QuerySelector("[data-testid=breakdown-account-percent]")!.TextContent))
            .Should().Equal(("Euro", "10.00%"), ("Main", "5.00%"));
    }

    [Fact]
    public void Criterion_19_a_trade_with_two_tags_counts_once_under_each()
    {
        var portfolio = Portfolios.Seed(UserId);
        var breakout = Labels.Seed(UserId, LabelKind.Tag, "Breakout");
        var earnings = Labels.Seed(UserId, LabelKind.Tag, "Earnings");
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m).WithLabels(breakout, earnings));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 90m).WithLabels(breakout));

        var cut = Render<Stats>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=breakdown-tag] [data-testid=breakdown-row]").Should().HaveCount(2));
        cut.FindAll("[data-testid=breakdown-tag] [data-testid=breakdown-row]")
            .Select(r => (r.QuerySelector("[data-testid=breakdown-label]")!.TextContent, r.QuerySelector("[data-testid=breakdown-trades]")!.TextContent))
            .Should().Equal(("Breakout", "2"), ("Earnings", "1"));
        cut.Markup.Should().Contain("counts once under each");
    }

    [Fact]
    public void Criterion_20_with_amounts_hidden_money_says_hidden_and_the_page_has_none_of_the_amounts()
    {
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 161.7m));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 90.3m, at: T0.AddDays(-1)));
        Preferences.Hide[UserId] = true;

        var cut = Render<Stats>();

        cut.WaitForAssertion(() => Text(cut, "stat-net-pnl").Should().Be("Hidden"));
        Text(cut, "currency-net-pnl").Should().Be("Hidden");
        Text(cut, "currency-fees").Should().Be("Hidden");
        Text(cut, "stat-win-rate").Should().Be("50.00%");
        Text(cut, "stat-profit-factor").Should().Be("6.36");
        Text(cut, "stat-total-r").Should().Be("+10.40R");
        cut.FindAll("[data-testid=chart-r-curve] svg").Should().NotBeEmpty();
        cut.FindAll("[data-testid=chart-money-curve]").Should().BeEmpty();
        cut.FindAll("[data-testid=breakdown-pnl-header]").Should().BeEmpty();
        cut.FindAll("[data-testid=breakdown-pnl]").Should().BeEmpty();
        var markup = HiddenMarkup.WithoutGuids(cut.Markup);
        foreach (var amount in new[] { "6,170", "6170", "970.00", "-970", "5,200", "5200" })
        {
            markup.Should().NotContain(amount);
        }
    }

    [Fact]
    public void Without_closed_trades_the_page_says_so()
    {
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Open(UserId, portfolio.Id, "TSLA"));

        var cut = Render<Stats>();

        cut.WaitForAssertion(() => cut.Find("[data-testid=stats-empty]").TextContent.Should().Contain("No closed trades match the filters"));
        Text(cut, "stats-left-out").Should().Contain("1 open trade");
    }

    [Fact]
    public void The_stats_filter_comes_from_the_url()
    {
        SeedFiveTrades();
        Nav.NavigateTo("/stats?outcome=win");

        var cut = Render<Stats>();

        cut.WaitForAssertion(() => Text(cut, "stat-trades").Should().Be("2"));
        Text(cut, "stat-win-rate").Should().Be("100.00%");
        cut.Find("[data-testid=view-journal]").GetAttribute("href").Should().Be("/journal?outcome=win");
    }

    [Fact]
    public void The_home_page_shows_this_months_headline_stats_and_links()
    {
        Clock.UtcNow = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        SeedFiveTrades();
        var portfolio = Portfolios.Items.Single();
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "LAST", 120m, at: new DateTimeOffset(2026, 11, 20, 15, 0, 0, TimeSpan.Zero)));

        var cut = Render<HomeSummary>();

        cut.WaitForAssertion(() => Text(cut, "home-trades").Should().Be("5"));
        Text(cut, "home-win-rate").Should().Be("40.00%");
        Text(cut, "home-total-r").Should().Be("+1.00R");
        Text(cut, "home-net-pnl").Should().Be("USD +100.00");
        cut.Find("[data-testid=home-stats]").GetAttribute("href").Should().Be("/stats?dates=closed&from=2026-12-01&to=2026-12-31");
        cut.Find("[data-testid=home-journal]").GetAttribute("href").Should().Be("/journal");
        cut.Find("[data-testid=home-new-trade]").GetAttribute("href").Should().Be("/trades/new");
    }

    [Fact]
    public void With_amounts_hidden_the_home_page_says_hidden()
    {
        Clock.UtcNow = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 161.7m));
        Preferences.Hide[UserId] = true;

        var cut = Render<HomeSummary>();

        cut.WaitForAssertion(() => Text(cut, "home-net-pnl").Should().Be("Hidden"));
        Text(cut, "home-total-r").Should().Be("+12.34R");
        HiddenMarkup.WithoutGuids(cut.Markup).Should().NotContain("6,170").And.NotContain("6170");
    }

    /// <summary>Net P&amp;L +200, +100, 0, -50, -150 in that close order, risking 100 each (R 2, 1, 0, -0.5, -1.5).</summary>
    private void SeedFiveTrades()
    {
        var portfolio = Portfolios.Seed(UserId);
        var exits = new[] { 110m, 105m, 100m, 97.5m, 92.5m };
        for (var i = 0; i < exits.Length; i++)
        {
            Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, $"T{i}", exits[i], at: T0.AddDays(i - 5), quantity: 20m));
        }
    }

    private static string Text<T>(IRenderedComponent<T> cut, string testId)
        where T : Microsoft.AspNetCore.Components.IComponent =>
        cut.Find($"[data-testid={testId}]").TextContent.Trim();

    private static List<string> BucketLabels(IRenderedComponent<Stats> cut) =>
        cut.FindAll("[data-testid=chart-r-distribution] text").Select(e => e.TextContent.Trim()).Where(t => t.EndsWith(')')).ToList();
}
