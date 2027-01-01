using System.Text.RegularExpressions;
using AngleSharp.Dom;
using MudBlazor;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages;
using TradeJournal.Web.Components.Pages.Journal;
using TradeJournal.Web.Components.Pages.Trades;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>
/// Added by QA for the UI fixes plan: the exact criterion 3 example on the page and the list, criterion 7's "Hidden with no
/// currency code and no number" on the list, journal and stats, criterion 8's times without seconds, and criterion 19's
/// home links. GUIDs are taken out of the markup before looking for hidden numbers.
/// </summary>
public sealed partial class UiFixesQaPagesTests : WebTestContext
{
    /// <summary>2027-01-01 15:00 in New York.</summary>
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);

    /// <summary>2026-12-20 10:00 in New York.</summary>
    private static readonly DateTimeOffset FirstBuy = new(2026, 12, 20, 15, 0, 0, TimeSpan.Zero);

    // 4,817 shares bought at 100 and sold at 107.13: net P&L 34,345.21.
    private static readonly string[] HiddenNumbers = ["4817", "4,817", "34,345", "34345", "481,700", "481700"];

    public UiFixesQaPagesTests()
        : base(Roles.User)
    {
    }

    [Fact]
    public void Criterion_3_an_open_call_shows_7_days_left_on_the_chip_and_the_list_and_19_at_entry()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = Trades.Seed(Call(portfolio.Id, closeAt: null));

        var page = RenderDetail(trade.Id);
        page.WaitForAssertion(() => page.Find("[data-testid=trade-dte-chip]").TextContent.Should().Be("7 DTE"));
        page.Find("[data-testid=metric-dte]").TextContent.Should().Be("7");
        page.Find("[data-testid=contract-dte-at-entry]").TextContent.Should().StartWith("DTE at entry: 19");
        page.Find("[data-testid=trade-title]").TextContent.Should().Be("AAPL 2027-01-08 210 C");

        var list = Render<Trades>();
        list.WaitForElement("[data-testid=trade-symbol]");
        list.Find("[data-testid=show-dte]").Change(true);
        list.WaitForAssertion(() => list.Find("[data-testid=trade-dte]").TextContent.Should().Be("7"));
    }

    [Fact]
    public void Criterion_3_the_same_call_closed_on_2026_12_24_shows_dte_at_close_15_and_no_chip()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = Trades.Seed(Call(portfolio.Id, closeAt: new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.Zero)));

        var page = RenderDetail(trade.Id);
        page.WaitForAssertion(() => page.Find("[data-testid=metric-dte]").TextContent.Should().Be("15"));
        page.Find("[data-testid=metric-dte]").ParentElement!.TextContent.Should().Contain("DTE at close");
        page.FindAll("[data-testid=trade-dte-chip]").Should().BeEmpty();
        page.Find("[data-testid=contract-dte-at-entry]").TextContent.Should().StartWith("DTE at entry: 19");
    }

    [Fact]
    public void Criterion_7_with_hiding_on_the_list_journal_and_stats_show_hidden_with_no_currency_code_and_no_number()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 107.13m, at: Now.AddDays(-3), quantity: 4817m));
        Preferences.Hide[UserId] = true;

        var list = Render<Trades>();
        list.WaitForAssertion(() => list.Find("[data-testid=trade-pnl]").TextContent.Trim().Should().Be("Hidden"));
        AssertHidden(list.Markup, list.Nodes, "the trades list");

        var journal = Render<Journal>();
        journal.WaitForAssertion(() => journal.Find("[data-testid=journal-card-pnl]").TextContent.Trim().Should().Be("Hidden"));
        AssertHidden(journal.Markup, journal.Nodes, "the journal");

        var stats = Render<Stats>();
        stats.WaitForAssertion(() => stats.Find("[data-testid=stat-net-pnl]").TextContent.Trim().Should().Be("Hidden"));
        stats.Find("[data-testid=currency-net-pnl]").TextContent.Trim().Should().Be("Hidden");
        AssertHidden(stats.Markup, stats.Nodes, "the stats page");
    }

    [Fact]
    public void Criterion_8_fill_times_have_no_seconds_and_the_list_shows_dates_with_the_time_in_a_tooltip()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m, at: new DateTimeOffset(2026, 12, 2, 14, 27, 45, TimeSpan.Zero)));

        var page = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=fills-table]");
        var whens = page.FindAll("[data-testid=fills-table] tbody tr").Select(r => r.QuerySelector("td")!.TextContent.Trim()).ToList();
        whens.Should().NotBeEmpty().And.OnlyContain(w => DateTimeNoSeconds().IsMatch(w));

        var list = Render<Trades>();
        list.WaitForElement("[data-testid=trade-opened]");
        var opened = list.Find("[data-testid=trade-opened]");
        opened.TextContent.Should().MatchRegex(@"^\d{4}-\d{2}-\d{2}$");
        opened.GetAttribute("title").Should().MatchRegex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}$");
    }

    [Fact]
    public void Criterion_14_leaving_the_trade_page_with_unsaved_changes_asks_first_and_stay_keeps_the_page()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = Trades.Seed(JournalTrades.Open(UserId, portfolio.Id, "MSFT", Now.AddDays(-4)));
        var nav = Services.GetRequiredService<Bunit.TestDoubles.BunitNavigationManager>();
        nav.NavigateTo($"/trades/{trade.Id}");
        Render<MudPopoverProvider>();
        var dialogs = Render<MudDialogProvider>();
        var page = Render<TradeDetail>(p => p.Add(x => x.Id, trade.Id));
        page.WaitForElement("[data-testid=detail-notes]");

        page.Find("[data-testid=detail-notes]").Change("Not saved yet.");
        page.WaitForElement("[data-testid=details-unsaved]");
        page.InvokeAsync(() => nav.NavigateTo("/trades"));

        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid=confirm-message]").TextContent.Should().Contain("aren't saved"));
        dialogs.Find("[data-testid=confirm-cancel]").Click();
        page.WaitForAssertion(() => nav.Uri.Should().EndWith($"/trades/{trade.Id}"));
    }

    [Fact]
    public void Criterion_19_the_signed_in_home_page_links_to_new_trade_trades_journal_and_stats()
    {
        AddAuthorization().SetAuthorized("user@example.com");

        var cut = Render<Home>();

        var links = cut.FindAll("[data-testid=home-links] a").Select(a => (a.TextContent.Trim(), a.GetAttribute("href"))).ToList();
        links.Should().Equal(("New trade", "/trades/new"), ("Trades", "/trades"), ("Journal", "/journal"), ("Stats", "/stats"));
    }

    private static void AssertHidden(string markup, INodeList nodes, string where)
    {
        var text = string.Concat(nodes.Select(n => n.TextContent));
        text.Should().Contain("Hidden", where);
        CodeNextToHidden().IsMatch(text).Should().BeFalse($"{where} never shows a currency code next to Hidden");
        CodeNextToHidden().IsMatch(markup).Should().BeFalse($"{where} markup never has a currency code next to Hidden");
        var clean = HiddenMarkup.WithoutGuids(markup);
        foreach (var number in HiddenNumbers)
        {
            clean.Should().NotContain(number, $"{where} must not carry a hidden amount");
        }
    }

    private IRenderedComponent<TradeDetail> RenderDetail(Guid id)
    {
        Render<MudPopoverProvider>();
        Render<MudDialogProvider>();
        return Render<TradeDetail>(p => p.Add(x => x.Id, id));
    }

    private Trade Call(Guid portfolioId, DateTimeOffset? closeAt)
    {
        var contract = new OptionContract(OptionType.Call, Strike.Create(210m), OptionExpiration.Create(new DateOnly(2027, 1, 8), FirstBuy), ContractMultiplier.Create(100));
        var trade = new Trade(UserId, portfolioId, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(4.2m), null, null, null, FirstBuy,
            InstrumentType.Option, contract);
        trade.SetInitialStop(Price.Create(3m), FirstBuy);
        trade.AddFill(FillSide.Buy, Quantity.Create(2m), Price.Create(4.2m), 1m, FirstBuy, FirstBuy);
        if (closeAt is { } at)
        {
            trade.AddFill(FillSide.Sell, Quantity.Create(2m), Price.Create(6.1m), 1m, at, at);
        }

        return trade;
    }

    [GeneratedRegex(@"[A-Z]{3}(\s|&nbsp;|&#xA0;)*Hidden")]
    private static partial Regex CodeNextToHidden();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}$")]
    private static partial Regex DateTimeNoSeconds();
}
