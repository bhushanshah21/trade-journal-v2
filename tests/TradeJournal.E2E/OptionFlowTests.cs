using System.Globalization;
using System.Text.RegularExpressions;
using TradeJournal.Domain.Trades;

namespace TradeJournal.E2E;

/// <summary>Options plan task 13: option trades through a real browser (acceptance criteria 1, 2, 3, 5, 12 and 14).</summary>
[Collection(AppCollection.Name)]
public sealed class OptionFlowTests(AppFixture app)
{
    [Fact]
    public async Task Plan_a_long_call_buy_2_sell_1_close_the_rest_then_the_admin_sees_the_contract_in_the_audit_trail()
    {
        var email = Steps.NewEmail("options");
        var expiration = OptionSteps.Today().AddDays(60);
        var label = OptionContract.FormatLabel("AAPL", OptionType.Call, 200m, expiration);
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, email);
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");

        // 1: plan the call.
        await page.GotoAsync("/trades/new");
        await OptionSteps.PlanAsync(page, "AAPL", OptionType.Call, "200", expiration, "5", "3", ("8", "50"), ("10", "50"));
        await Assertions.Expect(page.GetByTestId("trade-title")).ToHaveTextAsync(label);
        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Planned");
        await Assertions.Expect(page.GetByTestId("trade-option-type-chip")).ToHaveTextAsync("Call");

        // 2: buy 2 contracts at 5.00.
        await TradeSteps.AddFillAsync(page, "add-fill", "2", "5", "0");
        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Open");
        await Assertions.Expect(page.GetByTestId("metric-open-quantity")).ToHaveTextAsync("2");
        await Assertions.Expect(page.GetByTestId("metric-avg-entry")).ToHaveTextAsync("5.00");
        await Assertions.Expect(page.GetByTestId("metric-risk")).ToHaveTextAsync("400.00");
        await Assertions.Expect(page.GetByTestId("metric-risk-percent")).ToHaveTextAsync("1.60%");
        await Assertions.Expect(page.GetByTestId("metric-size-percent")).ToHaveTextAsync("4.00%");
        await Assertions.Expect(page.GetByTestId("metric-notional-percent")).ToHaveTextAsync("160.00%");
        await Assertions.Expect(page.GetByTestId("metric-dte")).ToHaveTextAsync("60");

        // 3: sell 1 at 8.00, then close the rest at 10.00.
        await TradeSteps.AddFillAsync(page, "add-exit", "1", "8", "0");
        await page.GetByTestId("add-exit").ClickAsync();
        await page.GetByTestId("fill-close-position").ClickAsync();
        await PortfolioSteps.FillAsync(page, "fill-price", "10");
        await page.GetByTestId("save-fill").ClickAsync();
        await Assertions.Expect(page.Locator(".mud-dialog")).ToHaveCountAsync(0);
        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Closed");
        await Assertions.Expect(page.GetByTestId("fill-row-quantity")).ToHaveTextAsync(["2", "1", "1"]);
        await Assertions.Expect(page.GetByTestId("fill-row-side")).ToHaveTextAsync(["Buy to open", "Sell to close", "Sell to close"]);
        await Assertions.Expect(page.GetByTestId("metric-avg-exit")).ToHaveTextAsync("9.00");
        await Assertions.Expect(page.GetByTestId("metric-gross-pnl")).ToHaveTextAsync("+800.00");
        await Assertions.Expect(page.GetByTestId("metric-net-pnl")).ToHaveTextAsync("+800.00");
        await Assertions.Expect(page.GetByTestId("metric-pnl-percent")).ToHaveTextAsync("+80.00%");
        await Assertions.Expect(page.GetByTestId("metric-account-percent")).ToHaveTextAsync("+3.20%");
        await Assertions.Expect(page.GetByTestId("metric-r")).ToHaveTextAsync("+2.00R");
        await Steps.SignOutAsync(page);

        // The admin sees three fill creates and the contract on the trade's create row.
        await Steps.SignInSuccessfullyAsync(page, app.AdminEmail, app.AdminPassword);
        await page.GotoAsync("/admin/audit");
        await page.GetByTestId("filter-user").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasText = email }).ClickAsync();
        await page.GetByTestId("filter-entity").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasTextString = "TradeFill" }).ClickAsync();
        var rows = page.GetByTestId("audit-grid").Locator("tbody tr");
        await Assertions.Expect(rows).ToHaveCountAsync(3);
        (await rows.Locator("td:nth-child(3)").AllInnerTextsAsync()).Select(a => a.Trim()).Should().OnlyContain(a => a == "Create");

        // Newest first, so the trade's Create row is the last one.
        await page.GetByTestId("filter-entity").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasTextRegex = new Regex(@"^\s*Trade\s*$") }).ClickAsync();
        await Assertions.Expect(rows.Locator("td:nth-child(4)").First).ToHaveTextAsync("Trade");
        await Assertions.Expect(rows.Last.Locator("td:nth-child(3)")).ToHaveTextAsync("Create");
        await rows.Last.ClickAsync();
        var after = page.GetByTestId("after-json");
        await Assertions.Expect(after).ToContainTextAsync("\"Instrument\": \"Option\"");
        await Assertions.Expect(after).ToContainTextAsync("\"OptionType\": \"Call\"");
        await Assertions.Expect(after).ToContainTextAsync("\"StrikePrice\": 200");
        await Assertions.Expect(after).ToContainTextAsync(expiration.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        await Assertions.Expect(after).ToContainTextAsync("\"Multiplier\": 100");
    }

    [Fact]
    public async Task Sell_a_put_and_close_it_as_expired()
    {
        var expiration = OptionSteps.Today().AddDays(-3);
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("expired-put"));
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");
        await page.GotoAsync("/trades/new");
        await page.GetByTestId("trade-direction").GetByText("Short", new() { Exact = true }).ClickAsync();
        await OptionSteps.PlanAsync(page, "SPY", OptionType.Put, "500", expiration, "4", "8");

        // 5: sold 1 contract at 4.00 before it expired; it's now past expiration.
        await page.GetByTestId("add-fill").ClickAsync();
        await PortfolioSteps.FillAsync(page, "fill-quantity", "1");
        await PortfolioSteps.FillAsync(page, "fill-price", "4");
        await PortfolioSteps.FillAsync(page, "fill-fees", "0");
        await PortfolioSteps.FillAsync(page, "fill-date", expiration.AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        await page.GetByTestId("save-fill").ClickAsync();
        await Assertions.Expect(page.Locator(".mud-dialog")).ToHaveCountAsync(0);
        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Open");
        await Assertions.Expect(page.GetByTestId("trade-past-expiration")).ToBeVisibleAsync();

        await page.GetByTestId("close-as-expired").ClickAsync();
        await page.Locator(".mud-dialog").GetByRole(AriaRole.Button, new() { Name = "Close as expired", Exact = true }).ClickAsync();

        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Closed");
        await Assertions.Expect(page.GetByTestId("fill-row-reason")).ToHaveTextAsync(["Trade", "Expired"]);
        await Assertions.Expect(page.GetByTestId("fill-row-side")).ToHaveTextAsync(["Sell to open", "Buy to close"]);
        await Assertions.Expect(page.GetByTestId("metric-net-pnl")).ToHaveTextAsync("+400.00");
        await Assertions.Expect(page.GetByTestId("metric-r")).ToHaveTextAsync("+1.00R");
        await Assertions.Expect(page.GetByTestId("trade-past-expiration")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Filter_the_list_by_options_and_see_the_contract_label()
    {
        var expiration = OptionSteps.Today().AddDays(30);
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("option-filter"));
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");
        await page.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(page, "MSFT");
        await page.GotoAsync("/trades/new");
        await OptionSteps.PlanAsync(page, "QQQ", OptionType.Put, "450", expiration, "6", "4");

        await page.GotoAsync("/trades");
        await Assertions.Expect(page.GetByTestId("trade-symbol")).ToHaveCountAsync(2);
        await page.GetByTestId("filter-instrument-options").ClickAsync();

        await Assertions.Expect(page.GetByTestId("trade-symbol")).ToHaveTextAsync([OptionContract.FormatLabel("QQQ", OptionType.Put, 450m, expiration)]);
        await page.GetByTestId("filter-instrument-stocks").ClickAsync();
        await Assertions.Expect(page.GetByTestId("trade-symbol")).ToHaveTextAsync(["MSFT"]);
    }

    [Fact]
    public async Task With_hide_dollar_amounts_an_option_trade_says_hidden_and_the_source_has_no_contracts_or_fees()
    {
        var expiration = OptionSteps.Today().AddDays(45);
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("hidden-option"));
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");
        await page.GotoAsync("/trades/new");
        await OptionSteps.PlanAsync(page, "NVDA", OptionType.Call, "150", expiration, "5", "3");
        await TradeSteps.AddFillAsync(page, "add-fill", "4817", "5", "3.21");
        await Assertions.Expect(page.GetByTestId("metric-open-quantity")).ToHaveTextAsync("4,817");
        var tradeUrl = page.Url;

        await page.GotoAsync("/settings");
        await page.GetByLabel("Hide dollar amounts").CheckAsync();
        await Assertions.Expect(page.GetByText("Dollar amounts are now hidden.")).ToBeVisibleAsync();

        await page.GotoAsync(tradeUrl);
        await Assertions.Expect(page.GetByTestId("metric-open-quantity")).ToHaveTextAsync("Hidden");
        await Assertions.Expect(page.GetByTestId("fill-row-quantity")).ToHaveTextAsync("Hidden");
        await Assertions.Expect(page.GetByTestId("fill-row-fees")).ToHaveTextAsync("Hidden");
        await Assertions.Expect(page.GetByTestId("metric-notional-percent")).ToContainTextAsync("%");
        await Assertions.Expect(page.GetByTestId("metric-dte")).ToHaveTextAsync("45");
        // GUIDs (the trade id in links, element ids) are taken out first: a random one can hold the digits 4817.
        var html = Regex.Replace(await page.ContentAsync(), "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", "<guid>");
        html.Should().NotContain("4,817").And.NotContain("4817").And.NotContain("3.21");
    }
}

internal static class OptionSteps
{
    /// <summary>Today's New York date, the date options expire on.</summary>
    public static DateOnly Today() => TradeStyleRule.MarketDate(DateTimeOffset.UtcNow);

    /// <summary>On the new trade form: picks Option and fills the contract, premiums, stop and targets, then saves.</summary>
    public static async Task PlanAsync(
        IPage page,
        string symbol,
        OptionType type,
        string strike,
        DateOnly expiration,
        string plannedPremium,
        string stop,
        params (string Price, string Percent)[] targets)
    {
        await page.GetByTestId("instrument-option").ClickAsync();
        await Assertions.Expect(page.GetByTestId("option-contract")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("input[data-testid=option-multiplier]")).ToHaveValueAsync("100");
        await page.GetByTestId("option-type").GetByText(type == OptionType.Call ? "Call" : "Put", new() { Exact = true }).ClickAsync();
        await PortfolioSteps.FillAsync(page, "trade-symbol-input", symbol);
        await PortfolioSteps.FillAsync(page, "option-strike", strike);
        await PortfolioSteps.FillAsync(page, "option-expiration", expiration.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        await PortfolioSteps.FillAsync(page, "trade-planned-entry", plannedPremium);
        await PortfolioSteps.FillAsync(page, "trade-initial-stop", stop);
        for (var i = 0; i < targets.Length; i++)
        {
            await PortfolioSteps.FillAsync(page, $"target-price-{i + 1}", targets[i].Price);
            await PortfolioSteps.FillAsync(page, $"target-percent-{i + 1}", targets[i].Percent);
        }

        await page.GetByTestId("save-trade").ClickAsync();
        await page.WaitForURLAsync(new Regex("/trades/[0-9a-f-]{36}$"));
        await Assertions.Expect(page.GetByTestId("trade-title")).ToHaveTextAsync(OptionContract.FormatLabel(symbol, type, decimal.Parse(strike, CultureInfo.InvariantCulture), expiration));
    }
}
