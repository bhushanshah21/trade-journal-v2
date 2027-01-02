using System.Text.RegularExpressions;

namespace TradeJournal.E2E;

/// <summary>Journal plan task 16: tags, screenshots, the journal and the stats through a real browser (criteria 1, 6, 8, 9, 11, 13, 20, 21 and 26).</summary>
[Collection(AppCollection.Name)]
public sealed class JournalFlowTests(AppFixture app)
{
    /// <summary>A 1 x 1 PNG.</summary>
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    [Fact]
    public async Task Tag_a_trade_and_add_a_mistake_then_filter_by_the_tag_and_keep_the_filter_on_the_journal_and_stats()
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("journal"));
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");

        // 1: a new tag and a new mistake are created when the trade saves.
        await page.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(page, "AAPL");
        await JournalSteps.AddLabelAsync(page, "trade-tags", "Breakout");
        await JournalSteps.AddLabelAsync(page, "trade-mistakes", "Chased entry");
        await page.GetByTestId("save-labels").ClickAsync();
        await Assertions.Expect(page.GetByText("Tags and mistakes saved.")).ToBeVisibleAsync();
        await page.ReloadAsync();
        await Assertions.Expect(page.GetByTestId("trade-tags-chip")).ToHaveTextAsync("Breakout");
        await Assertions.Expect(page.GetByTestId("trade-mistakes-chip")).ToHaveTextAsync("Chased entry");
        await TradeSteps.AddFillAsync(page, "add-fill", "100", "100", "0");
        await TradeSteps.AddFillAsync(page, "add-exit", "100", "110", "0");
        await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Closed");

        await page.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(page, "MSFT");

        // 11: filter by the tag on /trades; the filter goes into the URL.
        await page.GotoAsync("/trades");
        await Assertions.Expect(page.GetByTestId("trade-symbol")).ToHaveCountAsync(2);
        await page.GetByTestId("filter-more").ClickAsync();
        await page.GetByTestId("filter-tags").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasText = "Breakout" }).ClickAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForURLAsync(new Regex(@"/trades\?.*tag="));
        await Assertions.Expect(page.GetByTestId("trade-symbol")).ToHaveCountAsync(1);
        await Assertions.Expect(page.GetByTestId("trade-symbol")).ToHaveTextAsync("AAPL");
        await Assertions.Expect(page.GetByTestId("trade-label").First).ToHaveTextAsync("Breakout");
        var query = new Uri(page.Url).Query;

        // The filter is kept on the journal and the stats.
        await page.GetByTestId("view-journal").ClickAsync();
        await page.WaitForURLAsync(new Regex(@"/journal\?.*tag="));
        new Uri(page.Url).Query.Should().Be(query);
        await Assertions.Expect(page.GetByTestId("journal-card")).ToHaveCountAsync(1);
        await Assertions.Expect(page.GetByTestId("journal-card-title")).ToHaveTextAsync("AAPL");

        await page.GetByTestId("view-stats").ClickAsync();
        await page.WaitForURLAsync(new Regex(@"/stats\?.*tag="));
        new Uri(page.Url).Query.Should().Be(query);
        await Assertions.Expect(page.GetByTestId("stat-trades")).ToHaveTextAsync("1");
        await Assertions.Expect(page.GetByTestId("stat-win-rate")).ToHaveTextAsync("100.00%");

        // 26: the nav menu has the journal and the stats. The filter bar has a "Journal" link too, so look in the nav menu only.
        await JournalSteps.NavLink(page, "Journal").ClickAsync();
        await page.WaitForURLAsync("**/journal");
        await Assertions.Expect(page.GetByTestId("journal-card")).ToHaveCountAsync(2);
    }

    [Fact]
    public async Task Upload_a_screenshot_view_it_full_size_and_delete_it()
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("screenshot"));
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");
        await page.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(page, "AAPL");

        // 6: upload with a caption.
        await Assertions.Expect(page.GetByTestId("screenshots-empty")).ToBeVisibleAsync();
        await JournalSteps.UploadScreenshotAsync(page, Png, "Entry chart");
        await Assertions.Expect(page.GetByTestId("screenshot-caption")).ToHaveTextAsync("Entry chart");
        var image = page.GetByTestId("screenshot-image");
        await Assertions.Expect(image).ToBeVisibleAsync();
        var src = await image.GetAttributeAsync("src");
        src.Should().MatchRegex("/trades/[0-9a-f-]{36}/screenshots/[0-9a-f-]{36}$");
        var response = await page.APIRequest.GetAsync(src!);
        response.Status.Should().Be(200);
        response.Headers["content-type"].Should().Be("image/png");

        // View it full size.
        await page.GetByTestId("screenshot-view").ClickAsync();
        await Assertions.Expect(page.GetByTestId("screenshot-full")).ToBeVisibleAsync();
        await page.GetByTestId("screenshot-dialog-close").ClickAsync();
        await Assertions.Expect(page.Locator(".mud-dialog")).ToHaveCountAsync(0);

        // 8: delete it after confirming; the image is gone.
        await page.GetByTestId("screenshot-delete").ClickAsync();
        await Assertions.Expect(page.GetByText("Delete this screenshot? The image is removed for good.")).ToBeVisibleAsync();
        await page.Locator(".mud-dialog").GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();
        await Assertions.Expect(page.GetByTestId("screenshot-card")).ToHaveCountAsync(0);
        await Assertions.Expect(page.GetByTestId("screenshots-empty")).ToBeVisibleAsync();
        (await page.APIRequest.GetAsync(src!)).Status.Should().Be(404);
    }

    [Fact]
    public async Task Close_a_few_trades_and_check_the_headline_stats()
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("stats"));
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");

        // Stop 95 on 100 shares risks 500: +1,000 is 2R, -500 is -1R and 0 is a breakeven.
        foreach (var (symbol, exit) in new[] { ("AAPL", "110"), ("MSFT", "95"), ("TSLA", "100") })
        {
            await page.GotoAsync("/trades/new");
            await TradeSteps.PlanAsync(page, symbol);
            await TradeSteps.AddFillAsync(page, "add-fill", "100", "100", "0");
            await TradeSteps.AddFillAsync(page, "add-exit", "100", exit, "0");
            await Assertions.Expect(page.GetByTestId("trade-status-chip")).ToHaveTextAsync("Closed");
        }

        await page.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(page, "NVDA");

        // 13: the headline figures.
        await JournalSteps.NavLink(page, "Stats").ClickAsync();
        await page.WaitForURLAsync("**/stats");
        await Assertions.Expect(page.GetByTestId("stat-trades")).ToHaveTextAsync("3");
        await Assertions.Expect(page.GetByTestId("stat-outcomes")).ToHaveTextAsync("1 / 1 / 1");
        await Assertions.Expect(page.GetByTestId("stat-win-rate")).ToHaveTextAsync("33.33%");
        await Assertions.Expect(page.GetByTestId("stat-net-pnl")).ToContainTextAsync("500.00");
        await Assertions.Expect(page.GetByTestId("stat-profit-factor")).ToHaveTextAsync("2.00");
        await Assertions.Expect(page.GetByTestId("stat-total-r")).ToHaveTextAsync("+1.00R");
        await Assertions.Expect(page.GetByTestId("stat-expectancy")).ToHaveTextAsync("+0.33R");
        await Assertions.Expect(page.GetByTestId("stats-left-out")).ToContainTextAsync("1 planned trade");
        await Assertions.Expect(page.Locator("[data-testid=chart-r-curve] svg").First).ToBeVisibleAsync();

        // 26: the home page shows this month's stats.
        await page.GotoAsync("/");
        await Assertions.Expect(page.GetByTestId("home-trades")).ToHaveTextAsync("3");
        await Assertions.Expect(page.GetByTestId("home-total-r")).ToHaveTextAsync("+1.00R");
    }

    [Fact]
    public async Task With_hide_dollar_amounts_on_the_stats_say_hidden_and_screenshots_wait_for_show()
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("hidden-journal"));
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");
        await page.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(page, "NVDA");
        await TradeSteps.AddFillAsync(page, "add-fill", "100", "100", "0");
        await TradeSteps.AddFillAsync(page, "add-exit", "100", "161.7", "0");
        await JournalSteps.UploadScreenshotAsync(page, Png, "Exit chart");
        await Assertions.Expect(page.GetByTestId("screenshot-image")).ToBeVisibleAsync();
        var tradeUrl = page.Url;

        await page.GotoAsync("/settings");
        await page.GetByLabel("Hide dollar amounts").CheckAsync();
        await Assertions.Expect(page.GetByText("Dollar amounts are now hidden.")).ToBeVisibleAsync();

        var imageRequests = new List<string>();
        page.Request += (_, request) =>
        {
            if (request.Url.Contains("/screenshots/", StringComparison.Ordinal))
            {
                imageRequests.Add(request.Url);
            }
        };

        // 20: money says hidden, the rest still shows, and the source has none of the amounts.
        await page.GotoAsync("/stats");
        await Assertions.Expect(page.GetByTestId("stat-net-pnl")).ToHaveTextAsync("Hidden");
        await Assertions.Expect(page.GetByTestId("stat-win-rate")).ToHaveTextAsync("100.00%");
        await Assertions.Expect(page.GetByTestId("stat-total-r")).ToHaveTextAsync("+12.34R");
        await Assertions.Expect(page.GetByTestId("chart-money-curve")).ToHaveCountAsync(0);
        JournalSteps.WithoutGuids(await page.ContentAsync()).Should().NotContain("6,170").And.NotContain("6170");

        await page.GotoAsync("/");
        await Assertions.Expect(page.GetByTestId("home-net-pnl")).ToHaveTextAsync("Hidden");
        JournalSteps.WithoutGuids(await page.ContentAsync()).Should().NotContain("6,170").And.NotContain("6170");

        // 21: the journal and the trade page show placeholders and request no image.
        await page.GotoAsync("/journal");
        await Assertions.Expect(page.GetByTestId("journal-card-pnl")).ToHaveTextAsync("Hidden");
        await Assertions.Expect(page.GetByTestId("journal-card-placeholder")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByTestId("journal-card-screenshot")).ToHaveCountAsync(0);

        await page.GotoAsync(tradeUrl);
        await Assertions.Expect(page.GetByTestId("screenshot-placeholder")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByTestId("screenshot-image")).ToHaveCountAsync(0);
        imageRequests.Should().BeEmpty();

        // Show loads that image only.
        await page.GetByTestId("screenshot-show").ClickAsync();
        await Assertions.Expect(page.GetByTestId("screenshot-image")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByTestId("screenshot-placeholder")).ToHaveCountAsync(0);
        imageRequests.Should().ContainSingle();
    }

    [Fact]
    public async Task Another_user_gets_not_found_on_someone_elses_screenshot()
    {
        var owner = await app.NewPageAsync();
        await Steps.RegisterAsync(owner, Steps.NewEmail("shot-owner"));
        await owner.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(owner, "Main", "1000");
        await owner.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(owner, "MSFT");
        await JournalSteps.UploadScreenshotAsync(owner, Png, null);
        var src = await owner.GetByTestId("screenshot-image").GetAttributeAsync("src");
        (await owner.APIRequest.GetAsync(src!)).Status.Should().Be(200);

        // 9: the other user's request is not found, the same as a screenshot that doesn't exist.
        var other = await app.NewPageAsync();
        await Steps.RegisterAsync(other, Steps.NewEmail("shot-other"));
        var response = await other.APIRequest.GetAsync(src!);
        response.Status.Should().Be(404);
        (await response.BodyAsync()).Should().NotEqual(Png);
        (await other.APIRequest.GetAsync($"/trades/{Guid.NewGuid()}/screenshots/{Guid.NewGuid()}")).Status.Should().Be(404);
    }

    [Fact]
    public async Task Anonymous_visitors_opening_the_journal_pages_are_sent_to_sign_in()
    {
        var page = await app.NewPageAsync();

        foreach (var path in new[] { "/journal", "/stats", "/journal/labels" })
        {
            await page.GotoAsync(path);
            await page.WaitForURLAsync("**/account/login**");
            await Assertions.Expect(page.GetByTestId("login-form")).ToBeVisibleAsync();
        }
    }
}

internal static class JournalSteps
{
    /// <summary>A link in the nav menu, by its exact name (pages can have links with the same name, such as the filter bar's).</summary>
    public static ILocator NavLink(IPage page, string name) =>
        page.Locator(".mud-navmenu").GetByRole(AriaRole.Link, new() { Name = name, Exact = true });

    /// <summary>
    /// The page source with GUIDs taken out: MudBlazor element ids and trade ids in links are random, and a hidden amount made
    /// only of hex digits, such as 6170, can turn up inside one by chance.
    /// </summary>
    public static string WithoutGuids(string html) =>
        Regex.Replace(html, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", "<guid>");

    /// <summary>Types a new label into a picker and picks the "Add" suggestion.</summary>
    public static async Task AddLabelAsync(IPage page, string picker, string name)
    {
        var input = page.Locator($"input[data-testid={picker}-input], [data-testid={picker}-input] input").First;
        await input.FillAsync(name);
        await page.GetByTestId($"{picker}-new").ClickAsync();
        await Assertions.Expect(page.GetByTestId($"{picker}-chip").Filter(new() { HasText = name })).ToBeVisibleAsync();
    }

    /// <summary>On the trade page: uploads one PNG with an optional caption and waits for its card.</summary>
    public static async Task UploadScreenshotAsync(IPage page, byte[] png, string? caption)
    {
        var before = await page.GetByTestId("screenshot-card").CountAsync();
        if (caption is not null)
        {
            await PortfolioSteps.FillAsync(page, "screenshot-caption-input", caption);
        }

        await page.SetInputFilesAsync(
            "[data-testid=screenshot-upload] input[type=file]",
            new FilePayload { Name = "chart.png", MimeType = "image/png", Buffer = png });
        await Assertions.Expect(page.GetByTestId("screenshot-card")).ToHaveCountAsync(before + 1);
    }
}
