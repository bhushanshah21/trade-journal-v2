using System.Text.RegularExpressions;

namespace TradeJournal.E2E;

/// <summary>Dashboard plan task 12: the dashboard through a real browser (criteria 1, 3, 5, 10, 16, 17, 18, 22, 23 and 24).</summary>
[Collection(AppCollection.Name)]
public sealed class DashboardFlowTests(AppFixture app)
{
    [Fact]
    public async Task The_dashboard_shows_the_portfolios_and_its_tiles_lead_to_the_same_stats()
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("dash"));

        // 1 and 23: a new user lands on the dashboard, which asks for a portfolio.
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("Dashboard");
        await Assertions.Expect(page.GetByTestId("dash-no-portfolios")).ToBeVisibleAsync();
        await SeedAsync(page);

        // 5 and 10: the cards, the open positions and what needs attention.
        await page.GotoAsync("/");
        await Assertions.Expect(page.GetByTestId("dash-card")).ToHaveCountAsync(2);
        var main = page.GetByTestId("dash-card").Filter(new() { HasText = "Main" });
        await Assertions.Expect(main.GetByTestId("dash-card-balance")).ToHaveTextAsync("11,000.00");
        await Assertions.Expect(main.GetByTestId("dash-card-all-time-return")).ToHaveTextAsync("10.00%");
        await Assertions.Expect(main.GetByTestId("dash-card-open-risk")).ToHaveTextAsync("5.00%");
        var second = page.GetByTestId("dash-card").Filter(new() { HasText = "Second" });
        await Assertions.Expect(second.GetByTestId("dash-card-no-stop")).ToContainTextAsync("1 open trade has no stop");
        await Assertions.Expect(page.GetByTestId("dash-totals")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByTestId("dash-open-symbol")).ToHaveTextAsync(["MSFT", "TSLA"]);
        await Assertions.Expect(page.GetByTestId("dash-open-risk")).ToHaveTextAsync(["5.00%", "No stop"]);
        await Assertions.Expect(page.GetByTestId("dash-attention-nostop")).ToContainTextAsync("TSLA");
        await Assertions.Expect(page.GetByTestId("dash-attention-notreviewed")).ToContainTextAsync("AAPL");

        // 3 and 24: a tile opens the stats with the same dates and figures.
        await Assertions.Expect(page.GetByTestId("dash-trades")).ToHaveTextAsync("1");
        var netPnl = await page.GetByTestId("dash-net-pnl").InnerTextAsync();
        netPnl.Should().Contain("1,000.00");
        var profitFactor = await page.GetByTestId("dash-profit-factor").InnerTextAsync();
        await page.GetByTestId("dash-net-pnl-link").ClickAsync();
        await page.WaitForURLAsync(new Regex(@"/stats\?dates=closed&from=\d{4}-\d\d-01&to="));
        await Assertions.Expect(page.GetByTestId("stat-trades")).ToHaveTextAsync("1");
        await Assertions.Expect(page.GetByTestId("stat-net-pnl")).ToHaveTextAsync(netPnl);
        await Assertions.Expect(page.GetByTestId("stat-win-rate")).ToHaveTextAsync("100.00%");
        await Assertions.Expect(page.GetByTestId("stat-total-r")).ToHaveTextAsync("2.00R");
        await Assertions.Expect(page.GetByTestId("stat-profit-factor")).ToHaveTextAsync(profitFactor);
    }

    [Fact]
    public async Task The_period_and_the_portfolio_survive_a_reload_and_back_and_stay_private()
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("dash-scope"));
        await SeedAsync(page);
        await page.GotoAsync("/");
        await Assertions.Expect(page.GetByTestId("dash-card")).ToHaveCountAsync(2);

        // 16: choices go into the URL; a reload keeps them and Back undoes them one at a time.
        await page.GetByTestId("dash-portfolio").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasText = "Second" }).ClickAsync();
        await page.WaitForURLAsync(new Regex(@"/\?portfolio=[0-9a-f-]{36}$"));
        await Assertions.Expect(page.GetByTestId("dash-card")).ToHaveCountAsync(1);
        await Assertions.Expect(page.GetByTestId("dash-card-name")).ToHaveTextAsync("Second");
        await Assertions.Expect(page.GetByTestId("dash-open-symbol")).ToHaveTextAsync("TSLA");
        await page.GetByTestId("dash-period-all").ClickAsync();
        await page.WaitForURLAsync(new Regex(@"/\?period=all&portfolio="));
        await Assertions.Expect(page.GetByTestId("dash-dates")).ToHaveTextAsync("All time");
        var scoped = page.Url;

        await page.ReloadAsync();
        await Assertions.Expect(page.GetByTestId("dash-dates")).ToHaveTextAsync("All time");
        await Assertions.Expect(page.GetByTestId("dash-card-name")).ToHaveTextAsync("Second");

        await page.GoBackAsync();
        await Assertions.Expect(page.GetByTestId("dash-dates")).Not.ToHaveTextAsync("All time");
        await Assertions.Expect(page.GetByTestId("dash-card-name")).ToHaveTextAsync("Second");
        await page.GoBackAsync();
        await Assertions.Expect(page.GetByTestId("dash-card")).ToHaveCountAsync(2);

        // 17 and 18: another user following that address is told it isn't available and sees only their own.
        var other = await app.NewPageAsync();
        await Steps.RegisterAsync(other, Steps.NewEmail("dash-other"));
        await other.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(other, "Mine", "1000");
        await other.GotoAsync(scoped);
        await Assertions.Expect(other.GetByTestId("dash-unavailable")).ToHaveTextAsync("That portfolio isn't available.");
        await Assertions.Expect(other.GetByTestId("dash-card-name")).ToHaveTextAsync("Mine");
        other.Url.Should().NotContain("portfolio=");
        (await other.ContentAsync()).Should().NotContain("TSLA").And.NotContain("Second");
    }

    [Fact]
    public async Task With_hide_dollar_amounts_on_money_says_hidden_and_percentages_and_r_still_show()
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("dash-hidden"));
        await SeedAsync(page);
        await page.GotoAsync("/settings");
        await page.GetByLabel("Hide dollar amounts").CheckAsync();
        await Assertions.Expect(page.GetByText("Dollar amounts are now hidden.")).ToBeVisibleAsync();

        // 22.
        await page.GotoAsync("/");
        await Assertions.Expect(page.GetByTestId("dash-net-pnl")).ToHaveTextAsync("Hidden");
        await Assertions.Expect(page.GetByTestId("dash-win-rate")).ToHaveTextAsync("100.00%");
        await Assertions.Expect(page.GetByTestId("dash-total-r")).ToHaveTextAsync("2.00R");
        var main = page.GetByTestId("dash-card").Filter(new() { HasText = "Main" });
        await Assertions.Expect(main.GetByTestId("dash-card-balance")).ToHaveTextAsync("Hidden");
        await Assertions.Expect(main.GetByTestId("dash-card-open-risk-amount")).ToHaveTextAsync("Hidden");
        await Assertions.Expect(main.GetByTestId("dash-card-all-time-return")).ToHaveTextAsync("10.00%");
        await Assertions.Expect(main.GetByTestId("dash-card-open-risk")).ToHaveTextAsync("5.00%");
        await Assertions.Expect(page.GetByTestId("dash-r-curve")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByTestId("dash-money-curve")).ToHaveCountAsync(0);
        JournalSteps.WithoutGuids(await page.ContentAsync()).Should().NotContain("11,000").And.NotContain("10,000").And.NotContain("1,000.00");
    }

    /// <summary>
    /// "Main" (10,000) with AAPL closed at +1,000 (2R) and MSFT open risking 500, and "Second" (5,000) with TSLA open without a stop.
    /// </summary>
    private static async Task SeedAsync(IPage page)
    {
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "10000");
        await page.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(page, "AAPL");
        await TradeSteps.AddFillAsync(page, "add-fill", "100", "100", "0");
        await TradeSteps.AddFillAsync(page, "add-exit", "100", "110", "0");
        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Closed");
        await page.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(page, "MSFT");
        await TradeSteps.AddFillAsync(page, "add-fill", "100", "100", "0");
        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Open");

        await page.GotoAsync("/portfolios");
        await Assertions.Expect(page.GetByTestId("portfolios-grid")).ToContainTextAsync("Main");
        await PortfolioSteps.CreateAsync(page, "Second", "5000");
        await page.GotoAsync("/trades/new");
        await page.GetByTestId("trade-portfolio").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasText = "Second" }).ClickAsync();
        await PortfolioSteps.FillAsync(page, "trade-symbol-input", "TSLA");
        await page.GetByTestId("save-trade").ClickAsync();
        await page.WaitForURLAsync(new Regex("/trades/[0-9a-f-]{36}$"));
        await TradeSteps.AddFillAsync(page, "add-fill", "10", "100", "0");
        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Open");
    }
}
