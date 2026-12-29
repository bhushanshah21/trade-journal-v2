using MudBlazor.Services;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Layout;

namespace TradeJournal.Web.Tests;

/// <summary>Acceptance criterion 9 in the UI: the admin navigation is only shown to admins.</summary>
public sealed class NavMenuTests : BunitContext, IAsyncLifetime
{
    public NavMenuTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync() => await DisposeAsync();

    [Fact]
    public void Admin_links_are_hidden_from_users()
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("user@example.com");
        auth.SetRoles(Roles.User);

        var cut = Render<NavMenu>();

        cut.FindAll("a[href^='/admin']").Should().BeEmpty();
        cut.Markup.Should().NotContain("Audit trail");
        cut.FindAll("a[href='/settings']").Should().ContainSingle();
        cut.FindAll("a[href='/portfolios']").Should().ContainSingle();
        cut.FindAll("a[href='/trades']").Should().ContainSingle().Which.TextContent.Should().Contain("Trades");
        cut.Markup.IndexOf("Portfolios", StringComparison.Ordinal).Should().BeLessThan(cut.Markup.IndexOf(">Trades<", StringComparison.Ordinal));
        cut.Markup.IndexOf("Portfolios", StringComparison.Ordinal).Should().BeLessThan(cut.Markup.IndexOf(">Settings<", StringComparison.Ordinal));
    }

    [Fact]
    public void Admin_links_are_shown_to_admins()
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("admin@example.com");
        auth.SetRoles(Roles.Admin, Roles.User);

        var cut = Render<NavMenu>();

        cut.FindAll("a[href^='/admin']").Select(a => a.GetAttribute("href"))
            .Should().BeEquivalentTo("/admin/users", "/admin/settings", "/admin/audit");
    }

    [Fact]
    public void Anonymous_visitors_see_no_private_links()
    {
        AddAuthorization();

        var cut = Render<NavMenu>();

        cut.FindAll("a[href^='/admin']").Should().BeEmpty();
        cut.FindAll("a[href='/settings']").Should().BeEmpty();
        cut.FindAll("a[href='/portfolios']").Should().BeEmpty();
        cut.FindAll("a[href='/trades']").Should().BeEmpty();
        cut.FindAll("a[href='/journal']").Should().BeEmpty();
        cut.FindAll("a[href='/stats']").Should().BeEmpty();
    }

    [Fact]
    public void Journal_and_stats_follow_trades_for_signed_in_users()
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("user@example.com");
        auth.SetRoles(Roles.User);

        var cut = Render<NavMenu>();

        cut.FindAll("a[href='/journal']").Should().ContainSingle().Which.TextContent.Should().Contain("Journal");
        cut.FindAll("a[href='/stats']").Should().ContainSingle().Which.TextContent.Should().Contain("Stats");
        var hrefs = cut.FindAll("a").Select(a => a.GetAttribute("href")).ToList();
        hrefs.IndexOf("/trades").Should().BeLessThan(hrefs.IndexOf("/journal"));
        hrefs.IndexOf("/journal").Should().BeLessThan(hrefs.IndexOf("/stats"));
    }

    [Fact]
    public void The_first_item_is_the_dashboard_at_the_home_address()
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("user@example.com");
        auth.SetRoles(Roles.User);

        var cut = Render<NavMenu>();

        var first = cut.FindAll("a")[0];
        first.GetAttribute("href").Should().Be("/");
        first.TextContent.Trim().Should().Be("Dashboard");
    }
}
