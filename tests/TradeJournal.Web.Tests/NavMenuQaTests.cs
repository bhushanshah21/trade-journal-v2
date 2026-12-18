using MudBlazor.Services;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Layout;

namespace TradeJournal.Web.Tests;

/// <summary>
/// QA for criterion 26: the E2E flows find the Journal and Stats nav links inside <c>.mud-navmenu</c>, because the filter
/// bar on /trades, /journal and /stats has links with the same names. This pins that markup.
/// </summary>
public sealed class NavMenuQaTests : BunitContext, IAsyncLifetime
{
    public NavMenuQaTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync() => await DisposeAsync();

    [Fact]
    public void The_journal_and_stats_links_sit_inside_the_nav_menu()
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("user@example.com");
        auth.SetRoles(Roles.User);

        var cut = Render<NavMenu>();

        cut.FindAll(".mud-navmenu a[href='/journal']").Should().ContainSingle().Which.TextContent.Trim().Should().Be("Journal");
        cut.FindAll(".mud-navmenu a[href='/stats']").Should().ContainSingle().Which.TextContent.Trim().Should().Be("Stats");
    }
}
