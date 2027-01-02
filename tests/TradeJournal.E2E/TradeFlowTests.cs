namespace TradeJournal.E2E;

/// <summary>Plan task 17: trades through a real browser (acceptance criteria 1, 5, 6, 7, 11, 16, 17, 20 and 24).</summary>
[Collection(AppCollection.Name)]
public sealed class TradeFlowTests(AppFixture app)
{
    [Fact]
    public async Task Plan_scale_in_partly_exit_and_close_a_long_trade_then_the_admin_sees_the_fills_in_the_audit_trail()
    {
        var email = Steps.NewEmail("trader");
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, email);
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");

        // 1: plan the trade.
        await page.GetByRole(AriaRole.Link, new() { Name = "Trades" }).ClickAsync();
        await page.WaitForURLAsync("**/trades");
        await page.GetByTestId("new-trade-empty").ClickAsync();
        await page.WaitForURLAsync("**/trades/new");
        await Assertions.Expect(page.GetByTestId("target-row")).ToHaveCountAsync(3);
        await TradeSteps.PlanAsync(page, "AAPL");
        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Planned");

        // 5 and 6: two buys and a partial sell.
        await TradeSteps.AddFillAsync(page, "add-fill", "100", "100", "1");
        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Open");
        await TradeSteps.AddFillAsync(page, "add-fill", "100", "110", "1");
        await TradeSteps.AddFillAsync(page, "add-exit", "50", "120", "1");
        await Assertions.Expect(page.GetByTestId("metric-avg-entry")).ToHaveTextAsync("105.00");
        await Assertions.Expect(page.GetByTestId("metric-open-quantity")).ToHaveTextAsync("150");
        await Assertions.Expect(page.GetByTestId("metric-gross-pnl")).ToHaveTextAsync("+750.00");

        // 11: move the stop; R still uses the initial stop.
        await page.GetByRole(AriaRole.Tab, new() { Name = "Stop history" }).ClickAsync();
        await PortfolioSteps.FillAsync(page, "move-stop-input", "98");
        await page.GetByTestId("move-stop").ClickAsync();
        await Assertions.Expect(page.GetByTestId("stop-row")).ToHaveCountAsync(2);
        await Assertions.Expect(page.GetByTestId("metric-active-stop")).ToHaveTextAsync("98.00");

        // 7: close the rest by 100% of the open position.
        await page.GetByRole(AriaRole.Tab, new() { Name = "Fills" }).ClickAsync();
        await page.GetByTestId("add-exit").ClickAsync();
        await page.GetByTestId("fill-close-position").ClickAsync();
        await PortfolioSteps.FillAsync(page, "fill-price", "115");
        await page.GetByTestId("save-fill").ClickAsync();
        await Assertions.Expect(page.Locator(".mud-dialog")).ToHaveCountAsync(0);
        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Closed");
        await Assertions.Expect(page.GetByTestId("metric-avg-exit")).ToHaveTextAsync("116.25");
        await Assertions.Expect(page.GetByTestId("metric-gross-pnl")).ToHaveTextAsync("+2,250.00");
        await Assertions.Expect(page.GetByTestId("metric-net-pnl")).ToHaveTextAsync("+2,247.00");
        await Steps.SignOutAsync(page);

        // The admin sees the four fill creates by this user.
        await Steps.SignInSuccessfullyAsync(page, app.AdminEmail, app.AdminPassword);
        await page.GotoAsync("/admin/audit");
        await page.GetByTestId("filter-user").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasText = email }).ClickAsync();
        await page.GetByTestId("filter-entity").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasTextString = "TradeFill" }).ClickAsync();
        var rows = page.GetByTestId("audit-grid").Locator("tbody tr");
        await Assertions.Expect(rows).ToHaveCountAsync(4);
        (await rows.Locator("td:nth-child(3)").AllInnerTextsAsync()).Select(a => a.Trim()).Should().OnlyContain(a => a == "Create");
    }

    [Fact]
    public async Task Another_user_gets_not_found_on_someone_elses_trade()
    {
        var owner = await app.NewPageAsync();
        await Steps.RegisterAsync(owner, Steps.NewEmail("owner"));
        await owner.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(owner, "Main", "1000");
        await owner.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(owner, "MSFT");
        var tradeUrl = owner.Url;

        var other = await app.NewPageAsync();
        await Steps.RegisterAsync(other, Steps.NewEmail("other"));
        await other.GotoAsync(tradeUrl);
        await Assertions.Expect(other.GetByTestId("trade-missing")).ToHaveTextAsync("This trade no longer exists.");
        await other.GotoAsync("/trades");
        await Assertions.Expect(other.GetByTestId("trades-empty")).ToBeVisibleAsync();
        (await other.ContentAsync()).Should().NotContain("MSFT");
    }

    [Fact]
    public async Task With_hide_dollar_amounts_on_the_trade_page_says_hidden_and_the_source_has_no_quantity()
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("hidden-trade"));
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");
        await page.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(page, "NVDA");
        await TradeSteps.AddFillAsync(page, "add-fill", "13579", "100", "2.47");
        await Assertions.Expect(page.GetByTestId("metric-open-quantity")).ToHaveTextAsync("13,579");
        var tradeUrl = page.Url;

        await page.GotoAsync("/settings");
        await page.GetByLabel("Hide dollar amounts").CheckAsync();
        await Assertions.Expect(page.GetByText("Dollar amounts are now hidden.")).ToBeVisibleAsync();

        await page.GotoAsync(tradeUrl);
        await Assertions.Expect(page.GetByTestId("metric-open-quantity")).ToHaveTextAsync("Hidden");
        await Assertions.Expect(page.GetByTestId("fill-row-quantity")).ToHaveTextAsync("Hidden");
        await Assertions.Expect(page.GetByTestId("metric-size-percent")).ToContainTextAsync("%");
        var html = await page.ContentAsync();
        html.Should().NotContain("13,579").And.NotContain("13579").And.NotContain("2.47");
    }

    [Fact]
    public async Task Delete_a_trade_and_restore_it_from_show_deleted()
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("delete-trade"));
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");
        await page.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(page, "TSLA");

        await page.GetByTestId("trade-more").Locator("button").ClickAsync();
        await page.GetByTestId("delete-trade").ClickAsync();
        await page.Locator(".mud-dialog").GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();
        await page.WaitForURLAsync("**/trades");
        await Assertions.Expect(page.GetByTestId("trades-empty")).ToBeVisibleAsync();

        await page.GetByLabel("Show deleted").CheckAsync();
        await page.GetByTestId("restore-trade").ClickAsync();
        await page.GetByLabel("Show deleted").UncheckAsync();
        await Assertions.Expect(page.GetByTestId("trade-symbol")).ToHaveTextAsync("TSLA");
    }

    [Fact]
    public async Task Anonymous_visitors_opening_trades_are_sent_to_sign_in()
    {
        var page = await app.NewPageAsync();

        await page.GotoAsync("/trades");
        await page.WaitForURLAsync("**/account/login**");

        await page.GotoAsync($"/trades/{Guid.NewGuid()}");
        await page.WaitForURLAsync("**/account/login**");
        await Assertions.Expect(page.GetByTestId("login-form")).ToBeVisibleAsync();
    }
}

internal static class TradeSteps
{
    /// <summary>On the new trade form: a long with planned entry 100, stop 95, T1 110 50% and T2 120 50%.</summary>
    public static async Task PlanAsync(IPage page, string symbol)
    {
        await PortfolioSteps.FillAsync(page, "trade-symbol-input", symbol);
        await PortfolioSteps.FillAsync(page, "trade-planned-entry", "100");
        await PortfolioSteps.FillAsync(page, "trade-initial-stop", "95");
        await PortfolioSteps.FillAsync(page, "target-price-1", "110");
        await PortfolioSteps.FillAsync(page, "target-percent-1", "50");
        await PortfolioSteps.FillAsync(page, "target-price-2", "120");
        await PortfolioSteps.FillAsync(page, "target-percent-2", "50");
        await Assertions.Expect(page.GetByTestId("target-r-1")).ToHaveTextAsync("2.00R");
        await page.GetByTestId("save-trade").ClickAsync();
        await page.WaitForURLAsync(new System.Text.RegularExpressions.Regex("/trades/[0-9a-f-]{36}$"));
        await Assertions.Expect(page.GetByTestId("trade-title")).ToHaveTextAsync(symbol);
    }

    public static async Task AddFillAsync(IPage page, string button, string quantity, string price, string fees)
    {
        await page.GetByTestId(button).ClickAsync();
        await PortfolioSteps.FillAsync(page, "fill-quantity", quantity);
        await PortfolioSteps.FillAsync(page, "fill-price", price);
        await PortfolioSteps.FillAsync(page, "fill-fees", fees);
        await page.GetByTestId("save-fill").ClickAsync();
        await Assertions.Expect(page.Locator(".mud-dialog")).ToHaveCountAsync(0);
    }
}
