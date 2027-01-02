using Microsoft.Playwright;

namespace TradeJournal.E2E;

/// <summary>
/// ui-restyle task 14: the checks only a real browser can make (criteria 2, 4, 5, 6, 7, 15, 22, 23, 24 and 25). Each test
/// makes its own user, portfolio and trade.
/// </summary>
[Collection(AppCollection.Name)]
public sealed class RestyleFlowTests(AppFixture app)
{
    private static readonly string[] PhonePages = ["/", "/portfolios", "/trades", "/trades/new", "/journal", "/stats", "/journal/labels", "/settings"];

    [Fact]
    public async Task Criteria_7_15_and_24_at_375px_no_page_scrolls_sideways_and_lists_fold_their_filters()
    {
        var (page, tradeUrl) = await TraderWithATradeAsync(375, 812);

        foreach (var path in PhonePages.Append(tradeUrl))
        {
            await page.GotoAsync(path);
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Assertions.Expect(page.GetByTestId("page-header")).ToBeVisibleAsync();
            var (scroll, width) = await ScrollAsync(page);
            scroll.Should().BeLessThanOrEqualTo(width, $"{path} fits a 375px screen");
        }

        foreach (var path in new[] { "/trades", "/journal", "/stats" })
        {
            await page.GotoAsync(path);
            await Assertions.Expect(page.GetByTestId("filter-toggle")).ToBeVisibleAsync();
            await Assertions.Expect(page.GetByTestId("filter-symbol")).ToBeHiddenAsync();
        }

        await page.GotoAsync("/trades");
        await Assertions.Expect(page.GetByTestId("trade-row")).ToHaveCountAsync(1);
        await Assertions.Expect(page.GetByTestId("trades-grid").Locator("table")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task Criterion_7_on_a_phone_the_menu_opens_over_the_page_and_closes_after_a_tap()
    {
        var (page, _) = await TraderWithATradeAsync(375, 812);

        await page.GetByTestId("nav-toggle").ClickAsync();
        var drawer = page.GetByTestId("nav-drawer");
        await Assertions.Expect(drawer).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("mud-drawer--open"));
        await drawer.GetByRole(AriaRole.Link, new() { Name = "Journal" }).ClickAsync();

        await page.WaitForURLAsync("**/journal");
        await Assertions.Expect(drawer).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex("mud-drawer--open"));
        await Assertions.Expect(page.GetByTestId("appbar-new-trade-icon")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByTestId("user-menu")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Criterion_6_at_1440px_collapsing_the_sidebar_is_remembered_after_a_reload()
    {
        var (page, _) = await TraderWithATradeAsync(1440, 900);
        await Assertions.Expect(page.GetByTestId("nav-section-trading")).ToBeVisibleAsync();

        await page.GetByTestId("nav-collapse").ClickAsync();
        await Assertions.Expect(page.GetByTestId("nav-drawer")).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex("mud-drawer--open"));
        await page.ReloadAsync();

        await Assertions.Expect(page.GetByTestId("nav-drawer")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("mud-drawer-mini"));
        await Assertions.Expect(page.GetByTestId("nav-drawer")).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex("mud-drawer--open"));
    }

    [Fact]
    public async Task Criteria_2_and_25_the_theme_follows_the_device_then_the_users_choice_even_on_the_sign_in_page()
    {
        var context = await app.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = app.BaseUrl, ColorScheme = ColorScheme.Dark });
        var page = await context.NewPageAsync();
        await page.GotoAsync("/account/login");
        (await ThemeAsync(page)).Should().Be("dark", "a device set to dark gets dark on first visit");
        await Assertions.Expect(page.GetByTestId("auth-card")).ToBeVisibleAsync();

        await Steps.RegisterAsync(page, Steps.NewEmail("theme"));
        (await BackgroundAsync(page)).Should().Be("rgb(2, 6, 23)");

        await Steps.OpenUserMenuAsync(page);
        await page.GetByTestId("theme-light").ClickAsync();
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", "light");
        (await BackgroundAsync(page)).Should().Be("rgb(248, 250, 252)");

        await page.ReloadAsync();
        await Assertions.Expect(page.GetByTestId("page-header")).ToBeVisibleAsync();
        (await BackgroundAsync(page)).Should().Be("rgb(248, 250, 252)", "the choice survives a reload");

        await Steps.SignOutAsync(page);
        (await ThemeAsync(page)).Should().Be("light", "and applies to the sign-in page");
    }

    [Fact]
    public async Task Criterion_4_the_font_is_inter_from_the_app_and_nothing_goes_to_google_fonts()
    {
        var page = await app.NewPageAsync();
        var requests = new List<string>();
        page.Request += (_, r) => requests.Add(r.Url);

        await Steps.RegisterAsync(page, Steps.NewEmail("font"));
        await page.GotoAsync("/stats");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        requests.Should().NotContain(u => u.Contains("fonts.googleapis.com", StringComparison.Ordinal) || u.Contains("fonts.gstatic.com", StringComparison.Ordinal));
        requests.Should().Contain(u => u.Contains("/fonts/inter-latin-wght-normal.woff2", StringComparison.Ordinal));
        var family = await page.EvaluateAsync<string>("() => getComputedStyle(document.body).fontFamily");
        family.Should().StartWith("\"Inter Variable\"");
        (await page.EvaluateAsync<bool>("() => document.fonts.check('14px \"Inter Variable\"')")).Should().BeTrue();
    }

    [Fact]
    public async Task Criterion_5_every_stop_on_the_trade_page_shows_a_focus_ring()
    {
        var (page, tradeUrl) = await TraderWithATradeAsync(1440, 900);
        await page.GotoAsync(tradeUrl);
        await Assertions.Expect(page.GetByTestId("trade-metrics")).ToBeVisibleAsync();

        var missing = new List<string>();
        for (var i = 0; i < 30; i++)
        {
            await page.Keyboard.PressAsync("Tab");
            var focus = await page.EvaluateAsync<string[]>(
                "() => { const e = document.activeElement; if (!e || e === document.body) return ['', '']; const s = getComputedStyle(e); return [e.outerHTML.slice(0, 80), s.outlineStyle + ' ' + s.outlineWidth]; }");
            if (focus[0].Length > 0 && !focus[1].StartsWith("solid 2px", StringComparison.Ordinal))
            {
                missing.Add(focus[0]);
            }
        }

        missing.Should().BeEmpty("each focusable element shows the 2px ring");
    }

    [Fact]
    public async Task Criterion_22_with_reduced_motion_transitions_are_off()
    {
        var context = await app.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = app.BaseUrl, ReducedMotion = ReducedMotion.Reduce });
        var page = await context.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("motion"));

        var durations = await page.EvaluateAsync<string[]>(
            "() => [...document.querySelectorAll('a, button, .mud-nav-link, .mud-drawer')].map(e => getComputedStyle(e).transitionDuration)");

        durations.Should().NotBeEmpty().And.OnlyContain(d => d.Split(',', StringSplitOptions.TrimEntries).All(x => x == "0s"));
    }

    [Fact]
    public async Task Criterion_23_touch_targets_are_at_least_44px_on_a_phone()
    {
        var (page, tradeUrl) = await TraderWithATradeAsync(375, 812);

        foreach (var path in new[] { "/trades", tradeUrl })
        {
            await page.GotoAsync(path);
            await Assertions.Expect(page.GetByTestId("page-header")).ToBeVisibleAsync();
            var small = await page.EvaluateAsync<string[]>(
                "() => [...document.querySelectorAll('button, .mud-icon-button, a.mud-button-root')].filter(e => e.offsetParent !== null)" +
                ".map(e => [e, e.getBoundingClientRect()]).filter(([e, r]) => r.width > 0 && (r.height < 44 || r.width < 44))" +
                ".map(([e, r]) => e.outerHTML.slice(0, 80) + ' ' + Math.round(r.width) + 'x' + Math.round(r.height))");
            small.Should().BeEmpty($"every button on {path} is at least 44 by 44 pixels");
        }
    }

    private async Task<(IPage Page, string TradeUrl)> TraderWithATradeAsync(int width, int height)
    {
        var context = await app.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = app.BaseUrl, ViewportSize = new() { Width = width, Height = height } });
        var page = await context.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("restyle"));
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25000");
        await page.GotoAsync("/trades/new");
        await TradeSteps.PlanAsync(page, "AAPL");
        await TradeSteps.AddFillAsync(page, "add-fill", "100", "100", "1");
        var url = new Uri(page.Url).AbsolutePath;
        await page.GotoAsync("/");
        return (page, url);
    }

    private static async Task<(int Scroll, int Width)> ScrollAsync(IPage page)
    {
        var sizes = await page.EvaluateAsync<int[]>("() => [document.documentElement.scrollWidth, window.innerWidth]");
        return (sizes[0], sizes[1]);
    }

    private static Task<string> ThemeAsync(IPage page) => page.EvaluateAsync<string>("() => document.documentElement.getAttribute('data-theme')");

    private static Task<string> BackgroundAsync(IPage page) => page.EvaluateAsync<string>("() => getComputedStyle(document.body).backgroundColor");
}
