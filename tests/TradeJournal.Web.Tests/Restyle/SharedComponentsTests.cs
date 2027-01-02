using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Services;
using TradeJournal.Application.Journal;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Web.Components.Shared.Ui;

namespace TradeJournal.Web.Tests.Restyle;

/// <summary>ui-restyle task 5: the shared display components (criteria 11, 13, 20, 21).</summary>
public sealed class SharedComponentsTests : BunitContext, IAsyncLifetime
{
    public SharedComponentsTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync() => await DisposeAsync();

    [Theory]
    [InlineData("1,252.00", "1252", "+1,252.00")]
    [InlineData("USD 1,252.00", "1252", "USD +1,252.00")]
    [InlineData("2.02R", "2.02", "+2.02R")]
    [InlineData("6.58%", "6.58", "+6.58%")]
    [InlineData("-80.00", "-80", "\u221280.00")]
    [InlineData("USD -80.00", "-80", "USD \u221280.00")]
    [InlineData("0.00R", "0", "0.00R")]
    [InlineData("Hidden", null, "Hidden")]
    [InlineData("No stop", null, "No stop")]
    [InlineData("—", null, "—")]
    public void A_figure_reads_with_its_sign(string formatted, string? value, string expected) =>
        SignedFigure.Text(formatted, value is null ? null : decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(expected);

    [Fact]
    public void Profit_shows_a_plus_an_up_arrow_the_profit_colour_and_a_spoken_label()
    {
        var cut = Render<PnlText>(p => p.Add(x => x.Text, "USD 1,252.00").Add(x => x.Value, 1252m).Add(x => x.TestId, "pnl"));

        cut.Find("[data-testid=pnl]").TextContent.Should().Be("USD +1,252.00");
        cut.Find(".tj-pnl").ClassList.Should().Contain("tj-profit");
        cut.FindAll("svg").Should().ContainSingle("one up arrow");
        cut.Find("[data-testid=pnl-spoken]").TextContent.Should().Be("profit 1,252.00 USD");
    }

    [Fact]
    public void Loss_shows_a_minus_a_down_arrow_and_the_loss_colour()
    {
        var cut = Render<PnlText>(p => p.Add(x => x.Text, "-1.35R").Add(x => x.Value, -1.35m).Add(x => x.TestId, "r"));

        cut.Find("[data-testid=r]").TextContent.Should().Be("\u22121.35R");
        cut.Find(".tj-pnl").ClassList.Should().Contain("tj-loss");
        cut.Find("[data-testid=r-spoken]").TextContent.Should().Be("loss 1.35R");
        cut.Markup.Should().Contain("L13 16.17V5", "the arrow points down").And.NotContain("L11 7.83V19", "no up arrow");
    }

    [Fact]
    public void Zero_has_no_colour_and_no_arrow()
    {
        var cut = Render<PnlText>(p => p.Add(x => x.Text, "0.00R").Add(x => x.Value, 0m).Add(x => x.TestId, "r"));

        cut.Find("[data-testid=r]").TextContent.Should().Be("0.00R");
        cut.Find(".tj-pnl").ClassList.Should().Contain("tj-neutral");
        cut.FindAll("svg").Should().BeEmpty();
    }

    [Fact]
    public void A_hidden_amount_shows_hidden_with_an_eye_off_icon()
    {
        var cut = Render<PnlText>(p => p.Add(x => x.Text, "Hidden").Add(x => x.TestId, "pnl"));

        cut.Find("[data-testid=pnl]").TextContent.Should().Be("Hidden");
        cut.Find(".tj-hidden svg").Should().NotBeNull();
    }

    [Fact]
    public void A_stat_tile_shows_its_label_value_tone_icon_and_link()
    {
        var cut = Render<StatTile>(p => p
            .Add(x => x.Label, "Win rate")
            .Add(x => x.Value, "60.00%")
            .Add(x => x.Secondary, "6 of 10")
            .Add(x => x.Tone, Tone.Profit)
            .Add(x => x.Icon, Icons.Material.Outlined.Percent)
            .Add(x => x.Href, "/stats")
            .Add(x => x.TestId, "win"));

        cut.Find("a.tj-tile").GetAttribute("href").Should().Be("/stats");
        cut.Find(".tj-tile-label").TextContent.Should().Contain("Win rate");
        cut.Find("[data-testid=win]").TextContent.Should().Be("60.00%");
        cut.Find("[data-testid=win]").ClassList.Should().Contain("tj-profit");
        cut.Find("[data-testid=win]").ParentElement!.TextContent.Should().Contain("Win rate");
        cut.Find(".tj-tile-secondary").TextContent.Should().Be("6 of 10");
        cut.FindAll(".tj-tile-label svg").Should().ContainSingle();
    }

    [Fact]
    public void A_hidden_stat_tile_has_no_number_in_it()
    {
        var cut = Render<StatTile>(p => p.Add(x => x.Label, "Net P&L").Add(x => x.Value, "Hidden").Add(x => x.TestId, "net"));

        cut.Find("[data-testid=net]").TextContent.Should().Be("Hidden");
        cut.Find(".tj-hidden svg").Should().NotBeNull();
        cut.Find(".tj-tile").TextContent.Any(char.IsAsciiDigit).Should().BeFalse();
    }

    [Theory]
    [InlineData(TradeStatus.Planned, "mud-chip-color-info")]
    [InlineData(TradeStatus.Open, "mud-chip-color-primary")]
    [InlineData(TradeStatus.Closed, "mud-chip-color-default")]
    public void Each_status_has_its_colour(TradeStatus status, string colourClass)
    {
        var cut = Render<StatusChip>(p => p.Add(x => x.Status, status));

        cut.Find(".mud-chip").ClassList.Should().Contain(colourClass);
        cut.Find(".mud-chip").TextContent.Should().Contain(status.ToString());
    }

    [Fact]
    public void A_warning_chip_is_amber_with_an_icon()
    {
        var cut = Render<StatusChip>(p => p.Add(x => x.Warning, "Past expiration"));

        cut.Find(".mud-chip").ClassList.Should().Contain("mud-chip-color-warning");
        cut.Find(".mud-chip").TextContent.Should().Contain("Past expiration");
        cut.FindAll(".mud-chip svg").Should().NotBeEmpty();
    }

    [Fact]
    public void Four_labels_show_two_chips_and_plus_two_with_the_rest_in_the_tooltip()
    {
        IReadOnlyList<LabelDto> labels =
        [
            new(Guid.NewGuid(), LabelKind.Tag, "breakout"),
            new(Guid.NewGuid(), LabelKind.Tag, "earnings"),
            new(Guid.NewGuid(), LabelKind.Tag, "gap"),
            new(Guid.NewGuid(), LabelKind.Mistake, "chased"),
        ];

        var cut = Render<LabelChips>(p => p.Add(x => x.Labels, labels));

        cut.FindAll("[data-testid=label-chip]").Select(e => e.TextContent.Trim()).Should().Equal("breakout", "earnings");
        var more = cut.Find("[data-testid=label-more]");
        more.TextContent.Trim().Should().Be("+2");
        more.GetAttribute("aria-label").Should().Be("2 more: gap, chased");
    }

    [Fact]
    public void An_empty_state_has_an_icon_a_title_a_line_and_an_action()
    {
        RenderFragment action = b => b.AddMarkupContent(0, "<a href=\"/portfolios\">Create your first portfolio</a>");
        var cut = Render<EmptyState>(p => p
            .Add(x => x.Icon, Icons.Material.Outlined.AccountBalanceWallet)
            .Add(x => x.Title, "No portfolios yet")
            .Add(x => x.Text, "A portfolio holds your trades.")
            .Add(x => x.Action, action));

        cut.Find(".tj-empty-icon svg").Should().NotBeNull();
        cut.Find("[data-testid=empty-title]").TextContent.Should().Be("No portfolios yet");
        cut.Find(".tj-empty-text").TextContent.Should().Be("A portfolio holds your trades.");
        cut.Find("a").TextContent.Should().Be("Create your first portfolio");
    }

    [Fact]
    public void A_page_header_shows_the_title_breadcrumb_and_actions()
    {
        RenderFragment actions = b => b.AddMarkupContent(0, "<button>Add fill</button>");
        var cut = Render<PageHeader>(p => p
            .Add(x => x.Title, "AAPL")
            .Add(x => x.Breadcrumbs, new[] { new Crumb("Trades", "/trades"), new Crumb("AAPL") })
            .Add(x => x.Actions, actions));

        cut.Find("h1").TextContent.Should().Be("AAPL");
        cut.Find("[data-testid=breadcrumbs] a").GetAttribute("href").Should().Be("/trades");
        cut.Find("[data-testid=breadcrumbs] [aria-current=page]").TextContent.Should().Be("AAPL");
        cut.Find("[data-testid=page-actions] button").TextContent.Should().Be("Add fill");
    }

    [Fact]
    public void A_section_card_has_its_title_and_actions()
    {
        RenderFragment actions = b => b.AddMarkupContent(0, "<button>Save</button>");
        var cut = Render<SectionCard>(p => p.Add(x => x.Title, "Privacy").Add(x => x.Actions, actions).AddChildContent("<p>Body</p>"));

        cut.Find(".tj-section-title").TextContent.Should().Be("Privacy");
        cut.Find(".tj-section-head button").TextContent.Should().Be("Save");
        cut.Find(".tj-section p").TextContent.Should().Be("Body");
    }
}
