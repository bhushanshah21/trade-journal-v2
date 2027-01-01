using TradeJournal.Application.Journal;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Tests.Support;
using static TradeJournal.Infrastructure.Tests.Support.JournalSeed;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Journal plan task 6: the stored part of <see cref="JournalFilter"/> in SQL, and setup suggestions (criteria 9, 11, 12).</summary>
[Collection(PostgresCollection.Name)]
public sealed class JournalFilterRepositoryTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Each_stored_filter_field_matches_alone_and_combined()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("a@example.com", roles: Roles.User);
        var b = await host.CreateUserAsync("b@example.com", roles: Roles.User);
        var main = await PortfolioAsync(host, a);
        var second = await PortfolioAsync(host, a, "Second");
        var theirPortfolio = await PortfolioAsync(host, b);

        var orb = await OpenAsync(host, a, main, "AAPL", T0, setup: "ORB", rating: 4);
        var orbLower = await OpenAsync(host, a, main, "MSFT", T0.AddHours(1), setup: "orb ", direction: TradeDirection.Short, stop: 105m);
        var swing = await OpenAsync(host, a, second, "AMZN", T0.AddHours(2), setup: "Breakout", style: TradeStyle.Swing);
        var planned = await SendAsync(host, a, new CreateTradeCommand(main, "NVDA", TradeDirection.Long, null, 100m, 95m, [], null, null, null, null));
        await OpenAsync(host, b, theirPortfolio, "AAPL", T0, setup: "ORB", rating: 4);

        var breakout = await LabelAsync(host, a, LabelKind.Tag, "Breakout");
        var earnings = await LabelAsync(host, a, LabelKind.Tag, "Earnings");
        var moved = await LabelAsync(host, a, LabelKind.Mistake, "Moved stop");
        var theirTag = await LabelAsync(host, b, LabelKind.Tag, "Breakout");
        await LinkAsync(host, a, orb, breakout, earnings, moved);
        await LinkAsync(host, a, orbLower, breakout);

        async Task<IReadOnlyList<Guid>> List(JournalFilter filter)
        {
            await using var scope = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.User));
            var repo = scope.ServiceProvider.GetRequiredService<ITradeRepository>();
            var all = await repo.ListForJournalAsync(a.Id, filter, default);
            var page = await repo.ListForOwnerAsync(a.Id, filter, 0, 100, default);
            page.Items.Select(t => t.Id).Should().Equal(all.Select(t => t.Id), "the paged list and the journal list match the same trades");
            page.TotalCount.Should().Be(all.Count);
            return all.Select(t => t.Id).ToList();
        }

        (await List(new JournalFilter())).Should().Equal([planned, swing, orbLower, orb], "a planned trade sorts by its created time, which is now");
        (await List(new JournalFilter(PortfolioId: second))).Should().Equal(swing);
        (await List(new JournalFilter(PortfolioId: theirPortfolio))).Should().BeEmpty();
        (await List(new JournalFilter(Status: TradeStatus.Planned))).Should().Equal(planned);
        (await List(new JournalFilter(Symbol: "am"))).Should().Equal(swing);
        (await List(new JournalFilter(Direction: TradeDirection.Short))).Should().Equal(orbLower);
        // UI fixes 12: an open trade the user never styled that opened before today in New York matches Swing, as the list shows it.
        (await List(new JournalFilter(Style: TradeStyle.Swing))).Should().Equal(swing, orbLower, orb);
        (await List(new JournalFilter(Style: TradeStyle.Day))).Should().Equal(planned);
        (await List(new JournalFilter(Setup: "  oRb"))).Should().Equal(orbLower, orb);
        (await List(new JournalFilter(Rating: 4))).Should().Equal(orb);
        (await List(new JournalFilter(Instrument: InstrumentType.Option))).Should().BeEmpty();
        (await List(new JournalFilter(TagIds: [breakout.Id]))).Should().Equal(orbLower, orb);
        (await List(new JournalFilter(TagIds: [breakout.Id, earnings.Id]))).Should().Equal(orb);
        (await List(new JournalFilter(MistakeIds: [moved.Id]))).Should().Equal(orb);
        (await List(new JournalFilter(TagIds: [moved.Id]))).Should().BeEmpty("a mistake's id isn't a tag");
        (await List(new JournalFilter(TagIds: [theirTag.Id]))).Should().BeEmpty("another user's tag matches nothing");
        (await List(new JournalFilter(TagIds: [breakout.Id, theirTag.Id]))).Should().BeEmpty();
        (await List(new JournalFilter(PortfolioId: main, Setup: "orb", TagIds: [breakout.Id], Direction: TradeDirection.Long))).Should().Equal(orb);
        (await List(new JournalFilter(Sort: JournalSort.OpenedAsc))).Should().Equal(orb, orbLower, swing, planned);
    }

    [Fact]
    public async Task Date_ranges_match_the_open_date_or_the_close_date_and_close_sorts_put_unclosed_trades_last()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("a@example.com", roles: Roles.User);
        var main = await PortfolioAsync(host, a);

        var early = await OpenAsync(host, a, main, "AAPL", T0.AddDays(-5));
        await CloseAsync(host, a, early, T0.AddDays(-1));
        var late = await OpenAsync(host, a, main, "MSFT", T0.AddDays(-4));
        await CloseAsync(host, a, late, T0.AddHours(-1));
        var open = await OpenAsync(host, a, main, "AMZN", T0.AddDays(-2));

        await using var scope = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.User));
        var repo = scope.ServiceProvider.GetRequiredService<ITradeRepository>();
        async Task<IReadOnlyList<Guid>> List(JournalFilter filter) => (await repo.ListForJournalAsync(a.Id, filter, default)).Select(t => t.Id).ToList();

        // Exact edges are included.
        var byClose = new JournalFilter(DateBasis: JournalDateBasis.Closed, FromUtc: T0.AddDays(-1), ToUtc: T0.AddHours(-1));
        (await List(byClose with { Sort = JournalSort.ClosedDesc })).Should().Equal(late, early);
        (await List(byClose with { Sort = JournalSort.ClosedAsc })).Should().Equal(early, late);
        (await List(new JournalFilter(DateBasis: JournalDateBasis.Closed, FromUtc: T0.AddDays(-30)))).Should().NotContain(open);
        (await List(new JournalFilter(DateBasis: JournalDateBasis.Closed, ToUtc: T0))).Should().NotContain(open);

        (await List(new JournalFilter(FromUtc: T0.AddDays(-4), ToUtc: T0.AddDays(-2)))).Should().Equal(open, late);
        (await List(new JournalFilter(Sort: JournalSort.ClosedDesc))).Should().Equal(late, early, open);
        (await List(new JournalFilter(Sort: JournalSort.ClosedAsc))).Should().Equal(early, late, open);
    }

    [Fact]
    public async Task Setup_suggestions_give_one_spelling_per_setup_from_the_owners_active_trades()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("a@example.com", roles: Roles.User);
        var b = await host.CreateUserAsync("b@example.com", roles: Roles.User);
        var main = await PortfolioAsync(host, a);
        await PlannedAsync(host, a, main, setup: "ORB");
        await PlannedAsync(host, a, main, setup: "orb");
        await PlannedAsync(host, a, main, setup: "ORB");
        await PlannedAsync(host, a, main, setup: "Breakout");
        var deleted = await PlannedAsync(host, a, main, setup: "Gap fill");
        await SendAsync(host, a, new DeleteTradeCommand(deleted, await VersionAsync(host, a, deleted)));
        await PlannedAsync(host, b, await PortfolioAsync(host, b), setup: "Secret setup");

        await using var scope = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.User));
        var setups = await scope.ServiceProvider.GetRequiredService<ITradeRepository>().SetupsForOwnerAsync(a.Id, default);

        setups.Should().Equal("Breakout", "ORB");
    }

    [Fact]
    public async Task Ui_fixes_12_the_style_filter_keeps_hand_set_styles_and_trades_opened_today_and_the_form_knows_the_last_portfolio()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("style@example.com", roles: Roles.User);
        var main = await PortfolioAsync(host, a);
        var second = await PortfolioAsync(host, a, "Second");
        var byHand = await OpenAsync(host, a, main, "AAPL", T0, style: TradeStyle.Day);
        var today = await OpenAsync(host, a, second, "MSFT", DateTimeOffset.UtcNow.AddMinutes(-1));

        await using var scope = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.User));
        var repo = scope.ServiceProvider.GetRequiredService<ITradeRepository>();
        var day = await repo.ListForJournalAsync(a.Id, new JournalFilter(Style: TradeStyle.Day), default);
        var swing = await repo.ListForJournalAsync(a.Id, new JournalFilter(Style: TradeStyle.Swing), default);

        day.Select(t => t.Id).Should().Contain(byHand, "a style set by hand is never changed");
        swing.Select(t => t.Id).Should().NotContain(byHand);
        if (TradeStyleRule.MarketDate(DateTimeOffset.UtcNow.AddMinutes(-1)) == TradeStyleRule.MarketDate(DateTimeOffset.UtcNow))
        {
            day.Select(t => t.Id).Should().Contain(today, "a trade opened today in New York is still a day trade");
        }

        (await repo.LastUsedPortfolioIdAsync(a.Id, default)).Should().Be(second);
    }

    private static async Task<Guid> OpenAsync(
        TestHost host, AppUser user, Guid portfolioId, string symbol, DateTimeOffset at, string? setup = null, int? rating = null,
        TradeDirection direction = TradeDirection.Long, TradeStyle? style = null, decimal stop = 95m) =>
        await SendAsync(host, user, new CreateTradeCommand(
            portfolioId, symbol, direction, style, 100m, stop, [], setup, null, rating, new FirstFillInput(10m, 100m, 0m, at)));

    private static async Task CloseAsync(TestHost host, AppUser user, Guid tradeId, DateTimeOffset at) =>
        await SendAsync(host, user, new AddFillCommand(tradeId, FillSide.Sell, 10m, null, 110m, 0m, at, await VersionAsync(host, user, tradeId)));

    private static async Task<TradeLabel> LabelAsync(TestHost host, AppUser user, LabelKind kind, string name)
    {
        var label = new TradeLabel(user.Id, kind, LabelName.Create(name), T0);
        await using var scope = host.Scope(TestHost.Principal(user.Id, user.Email!, Roles.User));
        var labels = scope.ServiceProvider.GetRequiredService<ITradeLabelRepository>();
        labels.Add(label);
        await labels.SaveChangesAsync(default);
        return label;
    }

    private static async Task LinkAsync(TestHost host, AppUser user, Guid tradeId, params TradeLabel[] labels)
    {
        await using var scope = host.Scope(TestHost.Principal(user.Id, user.Email!, Roles.User));
        var trades = scope.ServiceProvider.GetRequiredService<ITradeRepository>();
        var trade = await trades.GetForUpdateAsync(tradeId, user.Id, false, default);
        trade!.SetLabels(labels, T0);
        await trades.SaveChangesAsync(default);
    }
}
