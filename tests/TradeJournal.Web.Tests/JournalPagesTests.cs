using Bunit.TestDoubles;
using MudBlazor;
using TradeJournal.Application.Journal;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Journal;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>Plan task 14: the journal view and the tags and mistakes page (criteria 4, 5, 11, 20 and 21 in the UI).</summary>
public sealed class JournalPagesTests : WebTestContext
{
    private static readonly DateTimeOffset T0 = JournalTrades.T0;

    public JournalPagesTests()
        : base(Roles.User)
    {
    }

    private BunitNavigationManager Nav => Services.GetRequiredService<BunitNavigationManager>();

    [Fact]
    public void Cards_are_grouped_by_the_day_the_trade_opened_newest_first_and_show_the_trade()
    {
        var portfolio = Portfolios.Seed(UserId);
        var breakout = Labels.Seed(UserId, LabelKind.Tag, "Breakout");
        var chased = Labels.Seed(UserId, LabelKind.Mistake, "Chased entry");
        var aapl = Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m, at: T0, setup: "ORB", notes: "Clean break.\nHeld to target.").WithLabels(breakout, chased));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 95m, at: T0.AddHours(1)));
        Trades.Seed(JournalTrades.Open(UserId, portfolio.Id, "TSLA", at: T0.AddDays(-1)));

        var cut = Render<Journal>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=journal-card]").Should().HaveCount(3));
        cut.FindAll("[data-testid=journal-day]").Select(e => e.TextContent).Should().Equal("Tuesday 8 December 2026", "Monday 7 December 2026");
        cut.FindAll("[data-testid=journal-card-title]").Select(e => e.TextContent).Should().Equal("MSFT", "AAPL", "TSLA");
        var card = cut.FindAll("[data-testid=journal-card]")[1];
        card.QuerySelector("[data-testid=journal-card-title]")!.GetAttribute("href").Should().Be($"/trades/{aapl.Id}");
        card.QuerySelector("[data-testid=journal-card-setup]")!.TextContent.Should().Contain("ORB");
        card.QuerySelectorAll("[data-testid=journal-card-label]").Select(e => e.TextContent.Trim()).Should().Equal("Breakout", "Chased entry");
        card.QuerySelector("[data-testid=journal-card-r]")!.TextContent.Should().Be("+2.00R");
        card.QuerySelector("[data-testid=journal-card-pnl-percent]")!.TextContent.Should().Be("+10.00%");
        card.QuerySelector("[data-testid=journal-card-pnl]")!.TextContent.Should().Be("USD +1,000.00");
        card.QuerySelector("[data-testid=journal-card-notes]")!.TextContent.Should().Contain("Clean break.").And.Contain("Held to target.");
    }

    [Fact]
    public void With_amounts_hidden_cards_say_hidden_and_the_page_has_no_dollar_amounts()
    {
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 113m, quantity: 137m));
        Preferences.Hide[UserId] = true;

        var cut = Render<Journal>();

        cut.WaitForAssertion(() => cut.Find("[data-testid=journal-card-pnl]").TextContent.Should().Be("Hidden"));
        cut.Find("[data-testid=journal-card-pnl-percent]").TextContent.Should().Be("+13.00%");
        cut.Find("[data-testid=journal-card-r]").TextContent.Should().Be("+2.60R");
        HiddenMarkup.WithoutGuids(cut.Markup).Should().NotContain("1,781").And.NotContain("1781");
    }

    [Fact]
    public async Task With_amounts_hidden_the_first_screenshot_waits_for_show()
    {
        var portfolio = Portfolios.Seed(UserId);
        var trade = Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m));
        var shot = trade.AddScreenshot(ScreenshotFormat.Png, 10, new string('b', 64), null, T0);
        Preferences.Hide[UserId] = true;
        var cut = Render<Journal>();
        cut.WaitForElement("[data-testid=journal-card-placeholder]");
        cut.FindAll("img").Should().BeEmpty();
        cut.Markup.Should().NotContain("/screenshots/");

        await cut.Find("[data-testid=journal-card-show]").ClickAsync(new());

        cut.Find("[data-testid=journal-card-screenshot]").GetAttribute("src").Should().Be(ScreenshotDto.UrlFor(trade.Id, shot.Id));
    }

    [Fact]
    public void Without_trades_the_journal_offers_a_new_trade_and_with_filters_it_offers_to_clear_them()
    {
        Portfolios.Seed(UserId);
        var empty = Render<Journal>();
        empty.WaitForAssertion(() => empty.Find("[data-testid=journal-empty]").TextContent.Should().Contain("No trades yet"));
        empty.Find("[data-testid=new-trade-empty]").GetAttribute("href").Should().Be("/trades/new");
        empty.Dispose();

        Nav.NavigateTo("/journal?symbol=ZZZ");
        var filtered = Render<Journal>();
        filtered.WaitForAssertion(() => filtered.Find("[data-testid=journal-empty]").TextContent.Should().Contain("No trades match the filters"));

        filtered.Find("[data-testid=journal-clear-filters]").Click();

        Nav.Uri.Should().EndWith("/journal");
        filtered.WaitForAssertion(() => filtered.Find("[data-testid=journal-empty]").TextContent.Should().Contain("No trades yet"));
    }

    [Fact]
    public void The_journal_reads_its_filter_from_the_url()
    {
        var portfolio = Portfolios.Seed(UserId);
        var breakout = Labels.Seed(UserId, LabelKind.Tag, "Breakout");
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m).WithLabels(breakout));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 110m));
        Nav.NavigateTo($"/journal?tag={breakout.Id}");

        var cut = Render<Journal>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=journal-card-title]").Select(e => e.TextContent).Should().Equal("AAPL"));
        cut.Find("[data-testid=view-trades]").GetAttribute("href").Should().Be($"/trades?tag={breakout.Id}");
        cut.Find("[data-testid=view-stats]").GetAttribute("href").Should().Be($"/stats?tag={breakout.Id}");
    }

    [Fact]
    public async Task The_journal_pages_twenty_cards_at_a_time()
    {
        var portfolio = Portfolios.Seed(UserId);
        for (var i = 0; i < 25; i++)
        {
            Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, $"T{i:00}", 110m, at: T0.AddMinutes(-i)));
        }

        var cut = Render<Journal>();
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=journal-card]").Should().HaveCount(20));

        await cut.FindAll("[data-testid=journal-pages] button").First(b => b.TextContent.Trim() == "2").ClickAsync(new());

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=journal-card-title]").Select(e => e.TextContent).Should().Equal("T20", "T21", "T22", "T23", "T24"));
    }

    [Fact]
    public void The_labels_page_lists_tags_and_mistakes_with_their_trade_counts()
    {
        var portfolio = Portfolios.Seed(UserId);
        var breakout = Labels.Seed(UserId, LabelKind.Tag, "Breakout");
        Labels.Seed(UserId, LabelKind.Tag, "Earnings");
        var chased = Labels.Seed(UserId, LabelKind.Mistake, "Chased entry");
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m).WithLabels(breakout, chased));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 110m).WithLabels(breakout));

        var cut = Render<JournalLabels>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=label-row]").Should().HaveCount(3));
        Rows(cut, "tags").Should().Equal(("Breakout", "2"), ("Earnings", "0"));
        Rows(cut, "mistakes").Should().Equal(("Chased entry", "1"));
    }

    [Fact]
    public async Task Renaming_a_tag_changes_it_everywhere_and_a_taken_name_is_refused()
    {
        var portfolio = Portfolios.Seed(UserId);
        var breakout = Labels.Seed(UserId, LabelKind.Tag, "Breakout");
        Labels.Seed(UserId, LabelKind.Tag, "Earnings");
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m).WithLabels(breakout));
        Render<MudPopoverProvider>();
        var provider = Render<MudDialogProvider>();
        var cut = Render<JournalLabels>();
        cut.WaitForElement("[data-testid=rename-label]");

        _ = cut.FindAll("[data-testid=rename-label]")[0].ClickAsync(new());
        provider.WaitForElement("[data-testid=label-name]");
        provider.Find("[data-testid=label-name]").Change("earnings");
        await provider.Find("[data-testid=save-label]").ClickAsync(new());
        provider.WaitForAssertion(() => provider.Markup.Should().Contain("You already have a tag called Earnings."));
        breakout.Name.Should().Be("Breakout");

        provider.Find("[data-testid=label-name]").Change("Range breakout");
        await provider.Find("[data-testid=save-label]").ClickAsync(new());

        cut.WaitForAssertion(() => Rows(cut, "tags").Should().Equal(("Earnings", "0"), ("Range breakout", "1")));
        breakout.Name.Should().Be("Range breakout");
    }

    [Fact]
    public async Task Deleting_a_tag_confirms_with_its_trade_count_and_removes_it_from_every_trade()
    {
        var portfolio = Portfolios.Seed(UserId);
        var breakout = Labels.Seed(UserId, LabelKind.Tag, "Breakout");
        for (var i = 0; i < 3; i++)
        {
            Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, $"T{i}", 110m).WithLabels(breakout));
        }

        Render<MudPopoverProvider>();
        var provider = Render<MudDialogProvider>();
        var cut = Render<JournalLabels>();
        cut.WaitForElement("[data-testid=delete-label]");

        _ = cut.Find("[data-testid=delete-label]").ClickAsync(new());
        provider.WaitForAssertion(() => provider.Markup.Should().Contain("Delete the tag Breakout? It is removed from 3 trades."));
        await provider.FindAll("button").First(b => b.TextContent.Trim() == "Delete").ClickAsync(new());

        cut.WaitForAssertion(() => cut.Find("[data-testid=labels-tags-empty]").TextContent.Should().Contain("No tags yet"));
        Trades.Labels.Should().BeEmpty();
        Trades.Items.Should().OnlyContain(t => t.LabelIds.Count == 0);
    }

    private static List<(string Name, string Count)> Rows(IRenderedComponent<JournalLabels> cut, string kind) =>
        cut.FindAll($"[data-testid=labels-{kind}] [data-testid=label-row]")
            .Select(r => (r.QuerySelector("[data-testid=label-row-name]")!.TextContent.Trim(), r.QuerySelector("[data-testid=label-row-count]")!.TextContent.Trim()))
            .ToList();
}
