using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TradeJournal.Domain.Dashboard;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages;
using TradeJournal.Web.Components.Pages.Dashboard;
using TradeJournal.Web.Components.Pages.Journal;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>Dashboard plan tasks 7 to 11 in the UI (criteria 1, 3, 5 to 7, 10, 11, 13 to 17 and 19 to 24).</summary>
public sealed class DashboardPageTests : WebTestContext
{
    /// <summary>Sunday 20 December 2026.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private const string December = "dates=closed&from=2026-12-01&to=2026-12-31";

    private readonly BunitAuthorizationContext _auth;

    public DashboardPageTests()
        : base(Roles.User)
    {
        Clock.UtcNow = Now;
        _auth = AddAuthorization(); // Services can't be added once something has rendered.
        Render<MudPopoverProvider>();
    }

    private BunitNavigationManager Nav => Services.GetRequiredService<BunitNavigationManager>();

    [Fact]
    public void Criterion_1_signed_in_users_get_the_dashboard_and_anonymous_visitors_the_sign_in_panel()
    {
        Portfolios.Seed(UserId);

        var anonymous = Render<Home>();
        anonymous.FindAll("h1").Should().ContainSingle().Which.TextContent.Should().Be("Welcome to TradeJournal");
        anonymous.Find("a[href='/account/login']").TextContent.Should().Be("Sign in");
        anonymous.FindComponents<DashboardView>().Should().BeEmpty();

        _auth.SetAuthorized("user@example.com");
        var signedIn = Render<Home>();
        signedIn.WaitForAssertion(() => signedIn.FindAll("[data-testid=dash-dates]").Should().ContainSingle());
        signedIn.FindAll("h1").Should().ContainSingle().Which.TextContent.Should().Be("Dashboard");
        Nav.Uri.Should().Be(Nav.BaseUri, "the defaults don't change the address");
        signedIn.Find("[data-testid=dash-period-month]").ClassList.Should().Contain("mud-toggle-item-selected");
        signedIn.FindAll("input").Select(i => i.GetAttribute("value")).Should().Contain("All portfolios");
        Text(signedIn, "dash-dates").Should().Be("1 to 31 December 2026");
    }

    [Fact]
    public void Criteria_3_and_24_the_tiles_show_the_months_figures_and_link_to_the_same_stats()
    {
        SeedFiveTrades();
        Trades.Seed(JournalTrades.Closed(UserId, Portfolios.Items.Single().Id, "LAST", 120m, at: new DateTimeOffset(2026, 11, 20, 15, 0, 0, TimeSpan.Zero)));

        var cut = RenderDashboard();

        Text(cut, "dash-trades").Should().Be("5");
        Text(cut, "dash-win-rate").Should().Be("40.00%");
        Text(cut, "dash-net-pnl").Should().Be("USD 100.00");
        Text(cut, "dash-total-r").Should().Be("1.00R");
        Text(cut, "dash-profit-factor").Should().Be("1.50");
        Text(cut, "dash-expectancy").Should().Be("0.20R");
        Text(cut, "dash-streak").Should().Be("Current streak: 2 losses");
        var links = cut.FindAll("[data-testid=dash-tiles] a");
        links.Should().HaveCount(6).And.OnlyContain(a => a.GetAttribute("href") == "/stats?" + December);
        links[0].GetAttribute("aria-label").Should().Be("Closed trades: 5. Open the stats.");

        // The stats page shows the same figures at that address.
        Nav.NavigateTo(links[0].GetAttribute("href")!);
        var stats = Render<Stats>();
        stats.WaitForAssertion(() => Text(stats, "stat-trades").Should().Be("5"));
        Text(stats, "stat-net-pnl").Should().Be("USD 100.00");
        Text(stats, "stat-profit-factor").Should().Be("1.50");
        Text(stats, "stat-expectancy").Should().Be("0.20R");
    }

    [Fact]
    public void Criterion_16_choices_go_into_the_url_and_back_restores_the_one_before()
    {
        var main = Portfolios.Seed(UserId, "Main");
        var euro = Portfolios.Seed(UserId, "Euro", currency: "EUR");
        Trades.Seed(JournalTrades.Closed(UserId, main.Id, "AAPL", 110m));
        Trades.Seed(JournalTrades.Open(UserId, main.Id, "MSFT"));
        Trades.Seed(JournalTrades.Closed(UserId, euro.Id, "SAP", 110m));
        var cut = RenderDashboard();
        cut.FindAll("[data-testid=dash-card]").Should().HaveCount(2);

        cut.Find("[data-testid=dash-period-year]").Click();
        cut.WaitForAssertion(() => Text(cut, "dash-dates").Should().Be("1 January to 31 December 2026"));
        Nav.Uri.Should().EndWith("/?period=year");
        Nav.History.First().Options.ReplaceHistoryEntry.Should().BeFalse("Back returns to the choice before");

        cut.InvokeAsync(() => cut.FindComponent<MudSelect<Guid>>().Instance.ValueChanged.InvokeAsync(euro.Id));
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=dash-card-name]").Select(e => e.TextContent).Should().Equal("Euro"));
        Nav.Uri.Should().EndWith($"/?period=year&portfolio={euro.Id}");
        cut.FindAll("[data-testid=dash-recent-symbol]").Select(e => e.TextContent).Should().Equal("SAP");
        cut.FindAll("[data-testid=dash-open-empty]").Should().ContainSingle();
        cut.FindAll("[data-testid=dash-totals]").Should().BeEmpty();
        cut.Find("[data-testid=dash-tiles] a").GetAttribute("href").Should().Contain($"portfolio={euro.Id}");
        cut.FindAll("input").Select(i => i.GetAttribute("value")).Should().Contain("Euro (EUR)");

        // What the browser's Back button does: the address changes and the page follows.
        Nav.NavigateTo("/?period=year");
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=dash-card]").Should().HaveCount(2));
        Nav.NavigateTo("/");
        cut.WaitForAssertion(() => Text(cut, "dash-dates").Should().Be("1 to 31 December 2026"));
    }

    [Fact]
    public void Criterion_16_a_reload_keeps_the_period_and_the_portfolio()
    {
        var main = Portfolios.Seed(UserId, "Main");
        Portfolios.Seed(UserId, "Other");
        Trades.Seed(JournalTrades.Closed(UserId, main.Id, "AAPL", 110m));
        Nav.NavigateTo($"/?period=week&portfolio={main.Id}");

        var cut = RenderDashboard();

        Text(cut, "dash-dates").Should().Be("14 to 20 December 2026");
        cut.FindAll("[data-testid=dash-card-name]").Select(e => e.TextContent).Should().Equal("Main");
    }

    [Theory]
    [InlineData("/?period=fortnight&portfolio=abc")]
    [InlineData("/?period=2&portfolio=")]
    public void Values_in_the_url_that_mean_nothing_are_ignored(string url)
    {
        Portfolios.Seed(UserId);
        Nav.NavigateTo(url);

        var cut = RenderDashboard();

        Text(cut, "dash-dates").Should().Be("1 to 31 December 2026");
        cut.FindAll("[data-testid=dash-unavailable]").Should().BeEmpty();
    }

    [Fact]
    public void Criterion_17_a_portfolio_that_isnt_the_users_falls_back_to_all_of_theirs()
    {
        Portfolios.Seed(UserId, "Mine");
        var theirs = Portfolios.Seed(Guid.NewGuid(), "Theirs");
        Trades.Seed(JournalTrades.Closed(theirs.OwnerUserId, theirs.Id, "SECRET", 110m));
        Nav.NavigateTo($"/?period=year&portfolio={theirs.Id}");

        var cut = RenderDashboard();

        var alert = cut.Find("[data-testid=dash-unavailable]");
        alert.TextContent.Trim().Should().Be("That portfolio isn't available.");
        alert.GetAttribute("role").Should().Be("alert");
        cut.FindAll("[data-testid=dash-card-name]").Select(e => e.TextContent).Should().Equal("Mine");
        cut.Markup.Should().NotContain("Theirs").And.NotContain("SECRET");
        Nav.Uri.Should().EndWith("/?period=year");
        Nav.History.First().Options.ReplaceHistoryEntry.Should().BeTrue("Back must not return to the address that doesn't work");
    }

    [Fact]
    public void Criteria_5_to_7_and_10_the_portfolio_card()
    {
        var portfolio = Portfolios.Seed(UserId, "Main", 10_000m);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 102m));
        Trades.Seed(JournalTrades.Open(UserId, portfolio.Id, "MSFT", stop: 98m));
        var free = Trades.Seed(JournalTrades.Open(UserId, portfolio.Id, "TSLA"));
        free.MoveStop(Price.Create(101m), Now);
        Trades.Seed(JournalTrades.Open(UserId, portfolio.Id, "NVDA", stop: null));

        var cut = RenderDashboard();

        Text(cut, "dash-card-starting-balance").Should().Be("10,000.00");
        Text(cut, "dash-card-balance").Should().Be("10,200.00");
        Text(cut, "dash-card-all-time-return").Should().Be("2.00%");
        Text(cut, "dash-card-period-pnl").Should().Be("200.00");
        Text(cut, "dash-card-period-return").Should().Be("2.00%");
        Text(cut, "dash-card-period-trades").Should().Be("1");
        Text(cut, "dash-card-open-trades").Should().Be("3");
        Text(cut, "dash-card-exposure").Should().Be("300.00%");
        Text(cut, "dash-card-open-risk").Should().Be("2.00%");
        Text(cut, "dash-card-open-risk-amount").Should().Be("200.00");
        Text(cut, "dash-card-no-stop").Should().StartWith("1 open trade has no stop");
        Text(cut, "dash-card-notes").Should().Contain("starting balance plus realised P&L").And.Contain("loss at the stop");
        cut.Find("[data-testid=dash-card-trades]").GetAttribute("href").Should().Be($"/trades?portfolio={portfolio.Id}&{December}");
        cut.Find("[data-testid=dash-card-stats]").GetAttribute("href").Should().Be($"/stats?portfolio={portfolio.Id}&{December}");
        cut.FindAll("[data-testid=dash-totals]").Should().BeEmpty("there is only one portfolio");

        cut.FindAll("[data-testid=dash-open-risk]").Select(e => e.TextContent).Should().BeEquivalentTo("2.00%", "Risk free", "No stop");
        cut.Find("[data-testid=dash-attention-nostop] a").GetAttribute("href").Should().Be($"/trades/{Trades.Items[^1].Id}");
    }

    [Fact]
    public void Criterion_15_several_portfolios_have_a_totals_row_with_money_per_currency_and_no_combined_percent()
    {
        var usd = Portfolios.Seed(UserId, "Main", 10_000m);
        var eur = Portfolios.Seed(UserId, "Euro", 20_000m, "EUR");
        Portfolios.Seed(UserId, "Unused");
        Trades.Seed(JournalTrades.Closed(UserId, usd.Id, "AAPL", 110m));
        Trades.Seed(JournalTrades.Closed(UserId, eur.Id, "SAP", 95m));

        var cut = RenderDashboard();

        cut.FindAll("[data-testid=dash-card-name]").Select(e => e.TextContent).Should().Equal("Euro", "Main", "Unused");
        cut.FindAll("[data-testid=dash-card-empty]").Should().ContainSingle().Which.TextContent.Should().Be("No trades yet");
        cut.Find("[data-testid=dash-card-new-trade]").GetAttribute("href").Should().Be("/trades/new");
        Text(cut, "dash-totals-net-pnl").Should().Be("EUR -500.00; USD 1,000.00");
        Text(cut, "dash-totals-trades").Should().Be("2");
        Text(cut, "dash-totals-win-rate").Should().Be("50.00%");
        Text(cut, "dash-totals-total-r").Should().Be("1.00R");
        cut.Find("[data-testid=dash-totals]").TextContent.Should().NotContain("eturn");
        Text(cut, "dash-profit-factor").Should().Be("EUR 0.00; USD No losses");
        cut.FindAll("[data-testid=dash-money-curve]").Should().HaveCount(2);
    }

    [Fact]
    public void Criterion_11_options_show_the_days_left_from_today()
    {
        var portfolio = Portfolios.Seed(UserId);
        var today = new DateOnly(2026, 12, 20);
        foreach (var days in new[] { -1, 0, 7, 8 })
        {
            Trades.Seed(Option(portfolio.Id, today.AddDays(days), opened: Now.AddDays(-60 + days)));
        }

        var cut = RenderDashboard();

        cut.FindAll("[data-testid=dash-open-past-expiration]").Should().ContainSingle();
        cut.FindAll("[data-testid=dash-open-days]").Select(e => e.TextContent).Should().Equal("0", "7", "8");
        cut.FindAll("[data-testid=dash-attention-expiringsoon] [data-testid=dash-attention-item]").Should().HaveCount(2);
        cut.Find("[data-testid=dash-attention-expiringsoon]").TextContent.Should().Contain("Expires today").And.Contain("Expires in 7 days");
        cut.Find("[data-testid=dash-attention-pastexpiration]").TextContent.Should().Contain("Expired 1 day ago");
    }

    [Fact]
    public void Criteria_13_and_14_long_lists_are_cut_with_the_number_left_out()
    {
        var portfolio = Portfolios.Seed(UserId);
        for (var i = 0; i < 60; i++)
        {
            Trades.Seed(JournalTrades.Open(UserId, portfolio.Id, $"T{i}", at: Now.AddHours(-i - 1), stop: i < 12 ? null : 95m));
        }

        var cut = RenderDashboard();

        var symbols = cut.FindAll("[data-testid=dash-open-symbol]");
        symbols.Should().HaveCount(50);
        symbols[0].TextContent.Should().Be("T59", "the oldest opened comes first");
        symbols[0].GetAttribute("href").Should().StartWith("/trades/");
        Text(cut, "dash-open-more").Should().Be("Showing the 50 oldest of 60 open trades.");
        cut.Find("[data-testid=dash-open-all]").GetAttribute("href").Should().Be("/trades?status=open");
        cut.Find("[data-testid=dash-open-table]").GetAttribute("aria-label").Should().Be("Open positions");
        cut.FindAll("[data-testid=dash-open-table] tbody td").Should().OnlyContain(td => !string.IsNullOrEmpty(td.GetAttribute("data-label")));

        cut.FindAll("[data-testid=dash-attention-item]").Should().HaveCount(10);
        Text(cut, "dash-attention-count").Should().Be("12");
        Text(cut, "dash-attention-more").Should().Be("and 2 more");
    }

    [Fact]
    public void Criterion_13_nothing_to_attend_to_shows_no_section()
    {
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m, notes: "Good entry"));

        RenderDashboard().FindAll("[data-testid=dash-attention]").Should().BeEmpty();
    }

    [Fact]
    public void Criteria_20_and_21_recent_trades_top_setups_and_the_curves()
    {
        var portfolio = Portfolios.Seed(UserId);
        var i = 0;
        foreach (var (setup, exit) in new[] { ("ORB", 115m), ("Pullback", 110m), ("Breakout", 95m), ("Gap", 102.5m), ("ORB", 100m), ("ORB", 100m) })
        {
            Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, $"T{i}", exit, at: JournalTrades.T0.AddDays(i++), setup: setup));
        }

        var cut = RenderDashboard();

        cut.FindAll("[data-testid=dash-setup-name]").Select(e => e.TextContent).Should().Equal("ORB", "Pullback", "Gap");
        cut.FindAll("[data-testid=dash-setup-pnl]")[0].TextContent.Should().Be("USD 1,500.00");
        cut.FindAll("[data-testid=dash-recent-symbol]").Select(e => e.TextContent).Should().Equal("T5", "T4", "T3", "T2", "T1");
        cut.FindAll("[data-testid=dash-r-curve] svg").Should().NotBeEmpty();
        Text(cut, "dash-r-curve-summary").Should().Be("Ends at 4.50R after 6 trades. Highest 5.00R, lowest 3.00R.");
        cut.Find("[data-testid=dash-r-curve] [role=img]").GetAttribute("aria-label").Should().Contain("Ends at 4.50R");
        Text(cut, "dash-money-curve-summary").Should().StartWith("Ends at USD 2,250.00 after 6 trades.");
        Text(cut, "dash-streak").Should().Be("Current streak: No streak");

        // Without a setup in the period the section goes; the recent trades stay.
        cut.Find("[data-testid=dash-period-today]").Click();
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=dash-setups]").Should().BeEmpty());
        cut.FindAll("[data-testid=dash-recent-symbol]").Should().HaveCount(5);
    }

    [Fact]
    public void Criterion_22_with_amounts_hidden_money_says_hidden_and_the_page_has_none_of_the_amounts()
    {
        var portfolio = Portfolios.Seed(UserId, balance: 54_321m);
        Portfolios.Seed(UserId, "Second", balance: 98_765m);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 161.7m, setup: "ORB"));
        Trades.Seed(JournalTrades.Open(UserId, portfolio.Id, "MSFT", stop: 86.69m));
        Preferences.Hide[UserId] = true;

        var cut = RenderDashboard();

        foreach (var id in new[]
        {
            "dash-net-pnl", "dash-card-starting-balance", "dash-card-balance", "dash-card-period-pnl", "dash-card-open-risk-amount",
            "dash-totals-net-pnl", "dash-open-pnl", "dash-recent-pnl",
        })
        {
            cut.FindAll($"[data-testid={id}]").Should().NotBeEmpty().And.OnlyContain(e => e.TextContent.Trim() == "Hidden");
        }

        cut.FindAll("[data-testid=dash-money-curve]").Should().BeEmpty();
        cut.FindAll("[data-testid=dash-setup-pnl]").Should().BeEmpty();
        Text(cut, "dash-win-rate").Should().Be("100.00%");
        Text(cut, "dash-total-r").Should().Be("12.34R");
        Text(cut, "dash-profit-factor").Should().Be("No losses");
        cut.FindAll("[data-testid=dash-card-exposure]")[0].TextContent.Should().Be("18.41%");
        cut.FindAll("[data-testid=dash-card-open-risk]")[0].TextContent.Should().Be("2.45%");
        cut.FindAll("[data-testid=dash-r-curve]").Should().ContainSingle();
        var markup = HiddenMarkup.WithoutGuids(cut.Markup);
        foreach (var amount in new[] { "6,170", "6170", "54,321", "54321", "98,765", "60,491", "60491", "1,331", "1331" })
        {
            markup.Should().NotContain(amount);
        }
    }

    [Fact]
    public void Criterion_23_without_portfolios_the_page_asks_for_the_first_one()
    {
        var cut = RenderDashboard("dash-no-portfolios");

        cut.Find("[data-testid=dash-no-portfolios] h2").TextContent.Should().Be("Create your first portfolio");
        cut.Find("[data-testid=dash-create-portfolio]").GetAttribute("href").Should().Be("/portfolios");
        cut.FindAll("[data-testid=dash-period]").Should().BeEmpty();
    }

    [Fact]
    public void Criterion_23_without_trades_the_page_asks_for_the_first_one()
    {
        Portfolios.Seed(UserId);

        var cut = RenderDashboard();

        cut.Find("[data-testid=dash-no-trades] h2").TextContent.Should().Be("Log your first trade");
        cut.Find("[data-testid=dash-first-trade]").GetAttribute("href").Should().Be("/trades/new");
        cut.FindAll("[data-testid=dash-tiles]").Should().BeEmpty();
    }

    [Fact]
    public void Criterion_23_with_nothing_closed_in_the_period_the_tiles_are_zero_and_the_rest_still_shows()
    {
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Open(UserId, portfolio.Id, "TSLA", stop: null));

        var cut = RenderDashboard();

        Text(cut, "dash-none-closed").Should().Be("No closed trades in this period");
        Text(cut, "dash-trades").Should().Be("0");
        Text(cut, "dash-win-rate").Should().Be("0.00%");
        Text(cut, "dash-net-pnl").Should().Be("USD 0.00");
        Text(cut, "dash-total-r").Should().Be("0.00R");
        Text(cut, "dash-profit-factor").Should().Be("—");
        Text(cut, "dash-expectancy").Should().Be("—");
        cut.FindAll("[data-testid=dash-open-symbol]").Should().ContainSingle();
        cut.FindAll("[data-testid=dash-attention-item]").Should().ContainSingle();
        cut.FindAll("[data-testid=dash-curve-empty]").Should().ContainSingle();
    }

    [Theory]
    [InlineData(null, null, "All time")]
    [InlineData("2026-12-20", "2026-12-20", "20 December 2026")]
    [InlineData("2026-12-01", "2026-12-31", "1 to 31 December 2026")]
    [InlineData("2026-10-01", "2026-12-31", "1 October to 31 December 2026")]
    [InlineData("2026-12-28", "2027-01-03", "28 December 2026 to 3 January 2027")]
    public void The_periods_days_read_without_repeating_themselves(string? from, string? to, string expected) =>
        DashboardFormat.Days(Day(from), Day(to)).Should().Be(expected);

    [Fact]
    public void Every_period_survives_the_trip_through_the_url()
    {
        foreach (var period in Enum.GetValues<DashboardPeriod>())
        {
            var selection = new DashboardSelection(period, Guid.NewGuid());
            DashboardQueryString.Parse("http://localhost" + DashboardQueryString.Uri(selection)).Should().Be(selection);
        }

        DashboardQueryString.Uri(DashboardSelection.Default).Should().Be("/");
    }

    private IRenderedComponent<DashboardView> RenderDashboard(string waitFor = "dash-dates")
    {
        var cut = Render<DashboardView>();
        cut.WaitForElement($"[data-testid={waitFor}]");
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=dash-loading]").Should().BeEmpty());
        return cut;
    }

    /// <summary>Net P&amp;L +200, +100, 0, -50, -150 in that close order, risking 100 each (R 2, 1, 0, -0.5, -1.5).</summary>
    private void SeedFiveTrades()
    {
        var portfolio = Portfolios.Seed(UserId);
        var exits = new[] { 110m, 105m, 100m, 97.5m, 92.5m };
        for (var i = 0; i < exits.Length; i++)
        {
            Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, $"T{i}", exits[i], at: JournalTrades.T0.AddDays(i - 5), quantity: 20m));
        }
    }

    private Trade Option(Guid portfolioId, DateOnly expiration, DateTimeOffset opened)
    {
        var contract = new OptionContract(OptionType.Call, Strike.Create(200m), OptionExpiration.FromStored(expiration), ContractMultiplier.Create(100));
        var trade = new Trade(UserId, portfolioId, Symbol.Create("AAPL"), TradeDirection.Long, null, null, null, null, null, opened, InstrumentType.Option, contract);
        trade.AddFill(FillSide.Buy, Quantity.Create(1m), Price.Create(3m), 0m, opened, opened);
        trade.SetInitialStop(Price.Create(1m), opened);
        return trade;
    }

    private static DateOnly? Day(string? value) =>
        value is null ? null : DateOnly.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private static string Text<T>(IRenderedComponent<T> cut, string testId)
        where T : IComponent =>
        cut.Find($"[data-testid={testId}]").TextContent.Trim();
}
