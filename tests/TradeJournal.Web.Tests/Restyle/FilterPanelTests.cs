using Bunit.TestDoubles;
using TradeJournal.Application.Journal;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Journal;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests.Restyle;

/// <summary>ui-restyle task 6: the filter panel (criteria 15 and 16).</summary>
public sealed class FilterPanelTests : WebTestContext
{
    public FilterPanelTests()
        : base(Roles.User)
    {
        AddAuthorization().SetAuthorized("tester@example.com");
    }

    [Fact]
    public async Task An_active_filter_shows_as_a_chip_and_removing_it_clears_that_filter_only()
    {
        JournalFilterModel? changed = null;
        var filter = JournalFilterModel.Empty with { Status = TradeStatus.Open, Symbol = "aapl" };

        var cut = Render<JournalFilterBar>(p => p
            .Add(x => x.Filter, filter)
            .Add(x => x.Current, "/trades")
            .Add(x => x.FilterChanged, (JournalFilterModel f) => changed = f));

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=filter-chip]").Select(e => e.TextContent.Trim()).Should().Equal("Symbol: AAPL", "Status: Open"));
        var statusChip = cut.FindAll("[data-testid=filter-chip]").Single(e => e.TextContent.Contains("Status", StringComparison.Ordinal));
        statusChip.GetAttribute("aria-label").Should().Be("Status: Open, remove filter");

        await statusChip.QuerySelector(".mud-chip-close-button")!.ClickAsync(new());

        changed.Should().NotBeNull();
        changed!.Status.Should().BeNull();
        changed.Symbol.Should().Be("aapl", "the other filter stays");
    }

    [Fact]
    public void The_filters_button_counts_active_filters_and_more_filters_counts_the_folded_ones()
    {
        var filter = JournalFilterModel.Empty with { Status = TradeStatus.Closed, Direction = TradeDirection.Long, Rating = 4 };

        var cut = Render<JournalFilterBar>(p => p.Add(x => x.Filter, filter).Add(x => x.Current, "/journal"));

        cut.WaitForAssertion(() => cut.Find("[data-testid=filter-toggle]").TextContent.Should().Contain("Filters (3)"));
        cut.Find("[data-testid=filter-more]").TextContent.Should().Contain("More filters (2)");
        cut.Find("[data-testid=more-filters]").ClassList.Should().NotContain("tj-more-open", "the folded filters stay folded until asked for");
    }

    [Fact]
    public async Task More_filters_opens_the_rest_and_keeps_the_same_filter_links()
    {
        var cut = Render<JournalFilterBar>(p => p.Add(x => x.Filter, JournalFilterModel.Empty with { Outcome = TradeOutcome.Win }).Add(x => x.Current, "/journal"));
        cut.WaitForElement("[data-testid=filter-more]");

        await cut.Find("[data-testid=filter-more]").ClickAsync(new());

        cut.Find("[data-testid=more-filters]").ClassList.Should().Contain("tj-more-open");
        cut.Find("[data-testid=filter-more]").TextContent.Should().Contain("Fewer filters");
        cut.Find("[data-testid=view-trades]").GetAttribute("href").Should().Contain("outcome=win");
    }

    [Fact]
    public void Tag_chips_keep_their_names()
    {
        var tag = Labels.Seed(UserId, LabelKind.Tag, "Breakout");
        var cut = Render<JournalFilterBar>(p => p.Add(x => x.Filter, JournalFilterModel.Empty with { TagIds = [tag.Id] }).Add(x => x.Current, "/trades"));

        cut.WaitForAssertion(() => cut.Find("[data-testid=filter-label-chip]").TextContent.Trim().Should().Be("Breakout"));
    }
}
