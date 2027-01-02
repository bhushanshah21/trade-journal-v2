using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Layout;
using TradeJournal.Web.Infrastructure;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests.Restyle;

/// <summary>ui-restyle task 3 and 4: the app shell and the theme choice (criteria 2, 6, 8, 9, 26).</summary>
public sealed class ShellTests : WebTestContext
{
    public ShellTests()
        : base(Roles.User)
    {
    }

    private IRenderedComponent<MainLayout> RenderLayout(params string[] roles) => RenderLayoutCore(roles);

    /// <summary>Renders the layout and waits for the first viewport report (a phone width here, where JS answers nothing).</summary>
    private IRenderedComponent<MainLayout> RenderLayoutCore(string[] roles)
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("tester@example.com");
        auth.SetRoles(roles.Length == 0 ? [Roles.User] : roles);
        RenderFragment body = b => b.AddMarkupContent(0, "<p data-testid=\"body\">Page</p>");
        var cut = Render<MainLayout>(p => p.Add(x => x.Body, body));
        cut.WaitForAssertion(() => cut.Find("[data-testid=nav-drawer]").ClassList.Should().Contain("mud-drawer-temporary"));
        return cut;
    }

    [Fact]
    public void The_sidebar_has_overview_trading_and_setup_for_users_and_no_admin()
    {
        var cut = RenderLayout();

        cut.FindAll(".tj-nav-section").Select(e => e.TextContent).Should().Equal("Overview", "Trading", "Setup");
        cut.FindAll("[data-testid=nav-menu] a").Select(a => a.GetAttribute("href"))
            .Should().Equal("/", "/trades", "/journal", "/stats", "/portfolios", "/journal/labels", "/settings");
    }

    [Fact]
    public void Admins_get_the_admin_section()
    {
        var cut = RenderLayout(Roles.Admin, Roles.User);

        cut.FindAll(".tj-nav-section").Select(e => e.TextContent).Should().Equal("Overview", "Trading", "Setup", "Admin");
        cut.FindAll("[data-testid=admin-nav] a").Select(a => a.GetAttribute("href")).Should().Equal("/admin/users", "/admin/settings", "/admin/audit");
    }

    [Fact]
    public void The_top_bar_has_the_brand_new_trade_and_the_user_menu()
    {
        var cut = RenderLayout();

        cut.Find("[data-testid=brand]").TextContent.Should().Contain("TradeJournal");
        cut.Find("[data-testid=appbar-new-trade]").GetAttribute("href").Should().Be("/trades/new");
        cut.Find("[data-testid=user-menu] button").GetAttribute("aria-label").Should().Be("Account menu");
        cut.Find("[data-testid=body]").TextContent.Should().Be("Page");
    }

    [Fact]
    public void The_amounts_hidden_chip_shows_only_while_amounts_are_hidden_and_links_to_settings()
    {
        var cut = RenderLayout();
        cut.FindAll("[data-testid=amounts-hidden-chip]").Should().BeEmpty();

        Services.GetRequiredService<ShellState>().SetAmountsHidden(true);

        cut.WaitForAssertion(() => cut.Find("[data-testid=amounts-hidden-chip]").GetAttribute("href").Should().Be("/settings"));
        cut.Find("[data-testid=amounts-hidden-chip]").TextContent.Should().Contain("Amounts hidden");

        Services.GetRequiredService<ShellState>().SetAmountsHidden(false);
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=amounts-hidden-chip]").Should().BeEmpty());
    }

    [Fact]
    public void The_chip_reads_the_users_setting_when_the_layout_loads()
    {
        Preferences.Hide[UserId] = true;

        var cut = RenderLayout();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=amounts-hidden-chip]").Should().ContainSingle());
    }

    [Fact]
    public async Task The_user_menu_has_the_email_account_theme_choice_and_sign_out()
    {
        var cut = RenderLayout();

        await cut.Find("[data-testid=user-menu] button").ClickAsync(new());

        cut.WaitForAssertion(() => cut.Find("[data-testid=current-user]").TextContent.Should().Be("tester@example.com"));
        cut.Find("[data-testid=menu-account]").GetAttribute("href").Should().Be("/account/manage");
        cut.FindAll("[data-testid^=theme-]").Select(e => e.GetAttribute("data-testid")).Should().Equal("theme-light", "theme-dark", "theme-device");
        var signOut = cut.Find("[data-testid=logout]");
        signOut.Closest("form")!.GetAttribute("action").Should().Be("/account/logout");
        signOut.Closest("form")!.GetAttribute("method").Should().Be("post");
    }

    [Fact]
    public async Task Picking_dark_switches_the_theme_at_once_and_saves_it_in_the_browser_only()
    {
        var saved = JSInterop.SetupVoid("tradeJournal.ui.setTheme", "dark", true);
        saved.SetVoidResult();
        var audit = Audit.Entries.Count;
        var cut = RenderLayout();
        IsDark(cut).Should().BeFalse();

        await cut.Find("[data-testid=user-menu] button").ClickAsync(new());
        await cut.WaitForElement("[data-testid=theme-dark]").ClickAsync(new());

        cut.WaitForAssertion(() => IsDark(cut).Should().BeTrue());
        saved.Invocations.Should().ContainSingle();
        Audit.Entries.Count.Should().Be(audit, "a theme choice is not user data the server keeps");
    }

    [Fact]
    public void A_saved_dark_choice_applies_when_the_layout_loads()
    {
        JSInterop.Setup<UiPreferences.JsUiState?>("tradeJournal.ui.state").SetResult(new UiPreferences.JsUiState("dark", true, true));

        var cut = RenderLayout();

        cut.WaitForAssertion(() => IsDark(cut).Should().BeTrue());
    }

    [Fact]
    public async Task Collapsing_the_sidebar_is_remembered_in_the_browser()
    {
        var saved = JSInterop.SetupVoid("tradeJournal.ui.setNavCollapsed", true);
        saved.SetVoidResult();
        var cut = RenderLayout();
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(Viewport(MudBlazor.Breakpoint.Lg)));
        cut.WaitForAssertion(() => cut.Find("[data-testid=nav-drawer]").ClassList.Should().Contain("mud-drawer--open"));

        await cut.Find("[data-testid=nav-collapse]").ClickAsync(new());

        saved.Invocations.Should().ContainSingle();
        cut.WaitForAssertion(() => cut.Find("[data-testid=nav-menu] a[href='/trades']").GetAttribute("aria-label").Should().Be("Trades", "collapsed links keep their names"));
    }

    [Fact]
    public async Task On_a_phone_the_menu_opens_over_the_page_and_closes_after_a_link_is_followed()
    {
        var cut = RenderLayout();
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(Viewport(MudBlazor.Breakpoint.Xs)));
        cut.WaitForAssertion(() => cut.Find("[data-testid=nav-drawer]").ClassList.Should().Contain("mud-drawer-temporary"));

        await cut.Find("[data-testid=nav-toggle]").ClickAsync(new());
        cut.WaitForAssertion(() => cut.Find("[data-testid=nav-drawer]").ClassList.Should().Contain("mud-drawer--open"));

        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/trades");

        cut.WaitForAssertion(() => cut.Find("[data-testid=nav-drawer]").ClassList.Should().NotContain("mud-drawer--open"));
    }

    [Fact]
    public async Task Between_960_and_1279_pixels_the_sidebar_starts_collapsed_to_icons()
    {
        var cut = RenderLayout();

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(Viewport(MudBlazor.Breakpoint.Md)));

        // MudDrawer itself follows the real window (a test has none), so check the layout's own choice: icons only, with names as tooltips.
        cut.WaitForAssertion(() => cut.Find("[data-testid=nav-menu] a[href='/stats']").GetAttribute("title").Should().Be("Stats"));
        cut.Find("[data-testid=nav-collapse]").GetAttribute("aria-label").Should().Be("Expand navigation");
    }

    private static MudBlazor.BrowserViewportEventArgs Viewport(MudBlazor.Breakpoint breakpoint) =>
        new(Guid.NewGuid(), new MudBlazor.Services.BrowserWindowSize(), breakpoint, true);

    /// <summary>The theme provider writes the dark palette's background when the page is dark.</summary>
    private static bool IsDark(IRenderedComponent<MainLayout> cut) => cut.Markup.Contains("--mud-palette-background: rgba(2,6,23,1)", StringComparison.Ordinal);
}
