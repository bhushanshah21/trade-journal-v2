using System.Text.RegularExpressions;
using Bunit.TestDoubles;
using MudBlazor;
using TradeJournal.Application.Journal;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages;
using TradeJournal.Web.Components.Pages.Admin;
using TradeJournal.Web.Components.Pages.Journal;
using TradeJournal.Web.Components.Pages.Portfolios;
using TradeJournal.Web.Components.Pages.Trades;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests.Restyle;

/// <summary>ui-restyle tasks 6 to 13 in bUnit: headers, sections, empty states, the trade page, the form's error summary and the charts.</summary>
public sealed partial class RestylePagesTests : WebTestContext
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    public RestylePagesTests()
        : base(Roles.User)
    {
        AddAuthorization().SetAuthorized("tester@example.com");
    }

    [Fact]
    public void Criterion_10_every_user_page_has_a_page_header_with_its_title()
    {
        Portfolios.Seed(UserId);

        Title(Render<Home>()).Should().Be("Welcome back");
        Title(Render<Portfolios>()).Should().Be("Portfolios");
        Title(Render<Trades>()).Should().Be("Trades");
        Title(Render<TradeNew>()).Should().Be("New trade");
        Title(Render<Journal>()).Should().Be("Journal");
        Title(Render<Stats>()).Should().Be("Stats");
        Title(Render<JournalLabels>()).Should().Be("Labels");
        Title(Render<Settings>()).Should().Be("Settings");
    }

    [Fact]
    public void Criterion_20_empty_pages_show_an_empty_state_with_the_right_action()
    {
        var portfolios = Render<Portfolios>();
        portfolios.WaitForAssertion(() => portfolios.Find("[data-testid=portfolios-empty]").ClassList.Should().Contain("tj-empty"));
        portfolios.Find("[data-testid=new-portfolio-empty]").TextContent.Trim().Should().Be("Create your first portfolio");

        var trades = Render<Trades>();
        trades.WaitForAssertion(() => trades.Find("[data-testid=trades-empty]").ClassList.Should().Contain("tj-empty"));

        var journal = Render<Journal>();
        journal.WaitForAssertion(() => journal.Find("[data-testid=journal-empty]").ClassList.Should().Contain("tj-empty"));

        var labels = Render<JournalLabels>();
        labels.WaitForAssertion(() => labels.Find("[data-testid=labels-tags-empty]").ClassList.Should().Contain("tj-empty"));

        var stats = Render<Stats>();
        stats.WaitForAssertion(() => stats.Find("[data-testid=stats-empty]").ClassList.Should().Contain("tj-empty"));
    }

    [Fact]
    public void Criterion_12_the_trade_page_groups_its_tiles_and_puts_its_actions_in_the_header()
    {
        var trade = SeedClosed(110m);
        Render<MudPopoverProvider>();

        var cut = Render<TradeDetail>(p => p.Add(x => x.Id, trade.Id));

        cut.WaitForElement("[data-testid=trade-metrics]");
        cut.FindAll(".tj-tile-group-title").Select(e => e.TextContent).Should().Equal("Result", "Position", "Risk", "Costs");
        cut.Find("[data-testid=tiles-result]").TextContent.Should().Contain("Net P&L").And.Contain("R").And.Contain("P&L %");
        cut.Find("[data-testid=tiles-costs]").TextContent.Should().Contain("Gross P&L").And.Contain("Fees");
        cut.FindAll("[data-testid=tiles-result] .tj-tile-large").Should().HaveCount(2, "net P&L and R are larger");
        var actions = cut.Find("[data-testid=page-actions]");
        actions.QuerySelector("[data-testid=add-fill]").Should().NotBeNull();
        actions.QuerySelector("[data-testid=trade-more]").Should().NotBeNull("Delete sits in the More menu");
        cut.FindAll(".mud-tab").Select(e => e.TextContent.Trim()).Should().Equal("Fills", "Stop history", "Targets", "Details");
        cut.Find("[data-testid=breadcrumbs] a").GetAttribute("href").Should().Be("/trades");
    }

    [Fact]
    public async Task Criterion_12_delete_is_in_the_more_menu_in_the_error_colour()
    {
        var trade = SeedClosed(110m);
        var popovers = Render<MudPopoverProvider>();
        var cut = Render<TradeDetail>(p => p.Add(x => x.Id, trade.Id));
        cut.WaitForElement("[data-testid=trade-more]");

        await cut.Find("[data-testid=trade-more] button").ClickAsync(new());

        popovers.WaitForAssertion(() => popovers.Find("[data-testid=delete-trade]").TextContent.Should().Contain("Delete trade"));
        popovers.Find("[data-testid=delete-trade] .tj-loss").Should().NotBeNull();
    }

    [Fact]
    public void Criterion_21_with_amounts_hidden_the_trade_page_tiles_say_hidden_with_the_icon()
    {
        var trade = SeedClosed(110m);
        Preferences.Hide[UserId] = true;

        var cut = Render<TradeDetail>(p => p.Add(x => x.Id, trade.Id));

        cut.WaitForAssertion(() => cut.Find("[data-testid=metric-net-pnl]").TextContent.Should().Be("Hidden"));
        cut.Find("[data-testid=metric-net-pnl]").Closest(".tj-hidden")!.QuerySelector("svg").Should().NotBeNull();
        cut.Find("[data-testid=metric-fees]").TextContent.Should().Be("Hidden");
        cut.Find("[data-testid=metric-pnl-percent]").TextContent.Should().Be("+10.00%", "percentages still show");
        HiddenMarkup.WithoutGuids(cut.Markup).Should().NotContain("1,000.00");
    }

    [Fact]
    public async Task Criterion_18_a_failed_save_lists_each_problem_at_the_top_with_a_link_and_keeps_the_field_errors()
    {
        Portfolios.Seed(UserId);
        Render<MudPopoverProvider>();
        var cut = Render<TradeNew>();
        cut.WaitForElement("[data-testid=trade-symbol-input]");
        cut.Find("[data-testid=trade-planned-entry]").Change("100");
        cut.Find("[data-testid=target-price-1]").Change("110");

        await cut.Find("[data-testid=save-trade]").ClickAsync(new());

        cut.WaitForElement("[data-testid=error-summary]");
        var links = cut.FindAll("[data-testid=error-summary-link]");
        links.Should().HaveCountGreaterThanOrEqualTo(2);
        links.Select(a => a.GetAttribute("href")).Should().Contain("trades/new#f-symbol").And.Contain("trades/new#f-targets");
        cut.Find("[data-testid=targets-error]").TextContent.Should().Be("T1 needs both a price and a %.", "the field keeps its own error");
        cut.Find("#f-symbol").Should().NotBeNull();
        Trades.Items.Should().BeEmpty();
    }

    [Fact]
    public void Criterion_19_the_r_distribution_puts_losing_buckets_in_one_series_and_winning_ones_in_the_other()
    {
        RBucket[] buckets = [new("Below -2", null, -2m, 1), new("-1 to 0", -1m, 0m, 2), new("0 to 1", 0m, 1m, 3), new("3 or more", 3m, null, 4)];

        buckets.Select(Stats.IsLoss).Should().Equal(true, true, false, false);
    }

    [Fact]
    public void Criterion_19_the_charts_draw_in_the_palette_colours()
    {
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 95m, at: T0.AddDays(1)));

        var cut = Render<Stats>();

        cut.WaitForElement("[data-testid=chart-r-distribution] svg");
        var markup = cut.Find("[data-testid=chart-r-distribution]").InnerHtml.ToUpperInvariant();
        markup.Should().Contain(Hex(Components.Layout.AppTheme.Light.Error)).And.Contain(Hex(Components.Layout.AppTheme.Light.Success));
        cut.Find("[data-testid=chart-r-curve]").InnerHtml.ToUpperInvariant().Should().Contain(Hex(Components.Layout.AppTheme.Light.Primary));
    }

    [Fact]
    public void Criterion_3_no_page_uses_a_raw_colour_or_an_inline_colour_style()
    {
        var pages = Path.Combine(RepoRoot(), "src", "TradeJournal.Web", "Components", "Pages");
        var offenders = Directory.EnumerateFiles(pages, "*.razor", SearchOption.AllDirectories)
            .SelectMany(file => File.ReadLines(file).Select((line, i) => (file, line, i)))
            .Where(x => RawHex().IsMatch(x.line) || InlineColour().IsMatch(x.line))
            .Select(x => $"{Path.GetFileName(x.file)}:{x.i + 1}: {x.line.Trim()}")
            .ToList();

        offenders.Should().BeEmpty("components use the palette's classes and variables, never a raw colour");
    }

    [GeneratedRegex("#[0-9A-Fa-f]{3,8}\\b")]
    private static partial Regex RawHex();

    [GeneratedRegex("Style=\"[^\"]*(color|background)\\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex InlineColour();

    private static string Hex(MudBlazor.Utilities.MudColor color) => color.ToString(MudBlazor.Utilities.MudColorOutputFormats.Hex).ToUpperInvariant();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TradeJournal.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static string Title<T>(IRenderedComponent<T> cut)
        where T : Microsoft.AspNetCore.Components.IComponent
    {
        cut.WaitForElement("[data-testid=page-header] h1");
        return cut.Find("[data-testid=page-header] h1").TextContent;
    }

    private Trade SeedClosed(decimal exit)
    {
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        return Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", exit));
    }
}
