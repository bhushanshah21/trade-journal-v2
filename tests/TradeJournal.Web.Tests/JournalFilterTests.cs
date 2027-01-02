using Bunit.TestDoubles;
using MudBlazor;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Journal;
using TradeJournal.Web.Components.Pages.Trades;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>Plan task 12: the shared filter bar keeps the filter in the URL, and the trades grid uses it (criteria 11 and 12 in the UI).</summary>
public sealed class JournalFilterTests : WebTestContext
{
    public JournalFilterTests()
        : base(Roles.User)
    {
    }

    private BunitNavigationManager Nav => Services.GetRequiredService<BunitNavigationManager>();

    [Fact]
    public void The_query_string_writes_and_reads_every_field()
    {
        var filter = new JournalFilterModel
        {
            PortfolioId = Guid.NewGuid(),
            Instrument = InstrumentType.Option,
            Status = TradeStatus.Closed,
            Symbol = "AAPL",
            Direction = TradeDirection.Short,
            Style = TradeStyle.Swing,
            Setup = "Opening range",
            TagIds = [Guid.NewGuid(), Guid.NewGuid()],
            MistakeIds = [Guid.NewGuid()],
            Outcome = TradeOutcome.Loss,
            HasStop = false,
            Rating = 4,
            DateBasis = JournalDateBasis.Closed,
            From = new DateOnly(2026, 12, 1),
            To = new DateOnly(2026, 12, 31),
            IncludeDeleted = true,
        };

        var query = JournalFilterQueryString.Write(filter);
        var read = JournalFilterQueryString.Parse("http://localhost/stats?" + query);

        read.Should().BeEquivalentTo(filter);
        read.SameAs(filter).Should().BeTrue();
        query.Should().Contain("setup=Opening%20range").And.Contain("dates=closed").And.Contain("from=2026-12-01").And.Contain("stop=without");
        JournalFilterQueryString.Write(JournalFilterModel.Empty).Should().BeEmpty();
        JournalFilterQueryString.Uri("/journal", JournalFilterModel.Empty).Should().Be("/journal");
    }

    [Fact]
    public void Values_that_dont_parse_are_ignored()
    {
        var read = JournalFilterQueryString.Parse("/trades?portfolio=nope&status=1&rating=9&tag=x&tag=" + Guid.Empty + "&from=12/01/2026&outcome=Win&stop=maybe");

        read.Should().BeEquivalentTo(JournalFilterModel.Empty with { Outcome = TradeOutcome.Win });
    }

    [Fact]
    public void The_grid_reads_the_filter_from_the_url_and_two_tags_match_only_trades_having_both()
    {
        var portfolio = Portfolios.Seed(UserId);
        var breakout = Labels.Seed(UserId, LabelKind.Tag, "Breakout");
        var earnings = Labels.Seed(UserId, LabelKind.Tag, "Earnings");
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m).WithLabels(breakout, earnings));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 90m).WithLabels(breakout));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "TSLA", 105m));
        Nav.NavigateTo($"/trades?tag={breakout.Id}&tag={earnings.Id}");

        var cut = Render<Trades>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Select(e => e.TextContent.Trim()).Should().Equal("AAPL"));
        cut.FindAll("[data-testid=trade-label]").Select(e => e.TextContent.Trim()).Should().Equal("Breakout");
        cut.Find("[data-testid=trade-label-more]").TextContent.Trim().Should().Be("+1", "the list shows one label and counts the rest (ui-fixes 2)");
        cut.FindAll("[data-testid=filter-label-chip]").Select(e => e.TextContent.Trim()).Should().Equal("Breakout", "Earnings");
    }

    [Fact]
    public void Changing_a_filter_writes_it_to_the_url_and_the_view_links_carry_it()
    {
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 90m));
        Nav.NavigateTo("/trades");
        var cut = Render<Trades>();
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Should().HaveCount(2));

        cut.Find("[data-testid=filter-symbol]").Input("MSFT");
        cut.Find("[data-testid=filter-symbol]").Blur();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Select(e => e.TextContent.Trim()).Should().Equal("MSFT"));
        Nav.Uri.Should().EndWith("/trades?symbol=MSFT");

        // The grid can show its new rows before the filter bar re-renders with the new filter (the symbol box answers on a
        // debounce timer), so wait for the view links too.
        cut.WaitForAssertion(() =>
        {
            cut.Find("[data-testid=view-journal]").GetAttribute("href").Should().Be("/journal?symbol=MSFT");
            cut.Find("[data-testid=view-stats]").GetAttribute("href").Should().Be("/stats?symbol=MSFT");
        });

        cut.Find("[data-testid=filter-instrument-options]").Click();

        cut.WaitForAssertion(() => cut.Find("[data-testid=trades-empty]").TextContent.Should().Contain("No trades match the filters"));
        Nav.Uri.Should().EndWith("/trades?instrument=option&symbol=MSFT");

        cut.Find("[data-testid=trades-clear-filters]").Click();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Should().HaveCount(2));
        Nav.Uri.Should().EndWith("/trades");
    }

    [Fact]
    public void Going_back_to_an_earlier_url_applies_its_filter()
    {
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 90m));
        Nav.NavigateTo("/trades");
        var cut = Render<Trades>();
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Should().HaveCount(2));

        Nav.NavigateTo("/trades?symbol=AAPL");

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Select(e => e.TextContent.Trim()).Should().Equal("AAPL"));
    }

    [Fact]
    public void A_close_date_range_matches_the_close_day_and_leaves_out_open_and_planned_trades()
    {
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m, at: JournalTrades.T0));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 110m, at: JournalTrades.T0.AddDays(-10)));
        Trades.Seed(JournalTrades.Open(UserId, portfolio.Id, "TSLA", at: JournalTrades.T0));
        Trades.Seed(JournalTrades.Planned(UserId, portfolio.Id, "NVDA", at: JournalTrades.T0));
        Nav.NavigateTo("/trades?dates=closed&from=2026-12-08&to=2026-12-08");

        var cut = Render<Trades>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Select(e => e.TextContent.Trim()).Should().Equal("AAPL"));
        cut.Find("[data-testid=filter-dates-closed]").ClassList.Should().Contain("mud-toggle-item-selected");
    }

    [Fact]
    public void The_grid_shows_closed_pnl_percent_and_r_and_sorts_by_r()
    {
        var portfolio = Portfolios.Seed(UserId);
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 105m, at: JournalTrades.T0));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "MSFT", 115m, at: JournalTrades.T0.AddDays(-1)));
        Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "TSLA", 95m, at: JournalTrades.T0.AddDays(-2)));
        var cut = Render<Trades>();
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Select(e => e.TextContent.Trim()).Should().Equal("AAPL", "MSFT", "TSLA"));
        cut.FindAll("[data-testid=trade-r]").Select(e => e.TextContent).Should().Equal("+1.00R", "+3.00R", "−1.00R");
        cut.FindAll("[data-testid=trade-pnl-percent]").Select(e => e.TextContent).Should().Equal("+5.00%", "+15.00%", "−5.00%");

        var header = cut.FindAll("th").First(th => th.TextContent.Trim() == "R");
        header.QuerySelector(".sortable-column-header")!.Click();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Select(e => e.TextContent.Trim()).Should().Equal("TSLA", "AAPL", "MSFT"));
    }

    [Fact]
    public void Grid_sorts_map_to_journal_sorts()
    {
        static SortDefinition<TradeSummaryDto> Def(string column, bool descending, IReadOnlyList<Func<TradeSummaryDto, object>> funcs, int index) =>
            new(column, descending, 0, funcs[index], null!);

        var funcs = typeof(TradeJournal.Web.Components.Pages.Trades.Trades).GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Where(f => f.FieldType == typeof(Func<TradeSummaryDto, object>))
            .ToDictionary(f => f.Name, f => (Func<TradeSummaryDto, object>)f.GetValue(null)!);
        var list = new[] { funcs["SortOpened"], funcs["SortClosed"], funcs["SortPnlPercent"], funcs["SortR"] };

        TradeJournal.Web.Components.Pages.Trades.Trades.SortOf(null).Should().Be(JournalSort.OpenedDesc);
        TradeJournal.Web.Components.Pages.Trades.Trades.SortOf(Def("Opened", false, list, 0)).Should().Be(JournalSort.OpenedAsc);
        TradeJournal.Web.Components.Pages.Trades.Trades.SortOf(Def("Closed", true, list, 1)).Should().Be(JournalSort.ClosedDesc);
        TradeJournal.Web.Components.Pages.Trades.Trades.SortOf(Def("P&L %", false, list, 2)).Should().Be(JournalSort.PnlPercentAsc);
        TradeJournal.Web.Components.Pages.Trades.Trades.SortOf(Def("R", true, list, 3)).Should().Be(JournalSort.RDesc);
    }
}
