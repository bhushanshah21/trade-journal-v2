using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests;

/// <summary>Journal plan task 7: tags and mistakes on trades, rename, delete, list and setups (criteria 1 to 5, 9, 23).</summary>
public sealed class LabelCommandTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    private readonly Guid _me = Guid.NewGuid();

    private (AppHarness App, Guid PortfolioId) Setup()
    {
        var app = new AppHarness(FakeCurrentUser.User(_me));
        return (app, app.Portfolios.Seed(_me, "Main", 25_000m, "USD").Id);
    }

    private static Task<Guid> PlannedAsync(AppHarness app, Guid portfolioId, string? setup = null, IReadOnlyList<string>? tags = null, IReadOnlyList<string>? mistakes = null) =>
        app.Dispatcher.Send(new CreateTradeCommand(portfolioId, "AAPL", TradeDirection.Long, null, 100m, 95m, [], setup, null, null, null, TagNames: tags, MistakeNames: mistakes));

    private static uint Version(AppHarness app, Guid id) => app.Trades.Items.Single(t => t.Id == id).Version;

    private static Task SetAsync(AppHarness app, Guid tradeId, IReadOnlyList<string> tags, IReadOnlyList<string> mistakes) =>
        app.Dispatcher.Send(new SetTradeLabelsCommand(tradeId, tags, mistakes, Version(app, tradeId)));

    private static async Task<IReadOnlyList<(LabelKind, string)>> LabelsOnAsync(AppHarness app, Guid tradeId) =>
        (await app.Dispatcher.Send(new GetMyTradeQuery(tradeId))).Labels.Select(l => (l.Kind, l.Name)).ToList();

    [Fact]
    public async Task New_names_create_labels_saved_with_the_trade_in_one_save()
    {
        var (app, portfolioId) = Setup();
        var id = await PlannedAsync(app, portfolioId);
        var saves = app.Trades.Saves;

        await SetAsync(app, id, ["Earnings", "Breakout"], ["Moved stop"]);

        app.Trades.Saves.Should().Be(saves + 1);
        app.Labels.Saves.Should().Be(0, "new labels are saved in the trade's own unit of work");
        app.Trades.Labels.Should().HaveCount(3).And.OnlyContain(l => l.OwnerUserId == _me);
        (await LabelsOnAsync(app, id)).Should().Equal((LabelKind.Tag, "Breakout"), (LabelKind.Tag, "Earnings"), (LabelKind.Mistake, "Moved stop"));
        var row = (await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter()))).Items.Single();
        row.Labels.Select(l => l.Name).Should().Equal("Breakout", "Earnings", "Moved stop");
    }

    [Fact]
    public async Task An_existing_name_is_reused_ignoring_case_and_spaces()
    {
        var (app, portfolioId) = Setup();
        var first = await PlannedAsync(app, portfolioId, tags: ["Breakout"]);
        var second = await PlannedAsync(app, portfolioId);

        await SetAsync(app, second, ["breakout ", "BREAKOUT"], []);

        app.Trades.Labels.Should().ContainSingle();
        (await LabelsOnAsync(app, second)).Should().Equal((LabelKind.Tag, "Breakout"));
        app.Trades.Items.Single(t => t.Id == first).LabelIds.Should().Equal(app.Trades.Items.Single(t => t.Id == second).LabelIds);
    }

    [Fact]
    public async Task A_tag_and_a_mistake_can_share_a_name()
    {
        var (app, portfolioId) = Setup();
        var id = await PlannedAsync(app, portfolioId, tags: ["Late"], mistakes: ["late"]);

        (await LabelsOnAsync(app, id)).Should().Equal((LabelKind.Tag, "Late"), (LabelKind.Mistake, "late"));
    }

    [Fact]
    public async Task Saving_the_same_set_writes_nothing()
    {
        var (app, portfolioId) = Setup();
        var id = await PlannedAsync(app, portfolioId, tags: ["Breakout"]);
        var saves = app.Trades.Saves;

        await SetAsync(app, id, [" breakout"], []);

        app.Trades.Saves.Should().Be(saves);
    }

    public static TheoryData<string[], string[], string, string> BadNames()
    {
        var data = new TheoryData<string[], string[], string, string>();
        data.Add([" "], [], "TagNames[0]", LabelName.RequiredMessage);
        data.Add(["ok", new string('x', 41)], [], "TagNames[1]", LabelName.TooLongMessage);
        data.Add([], ["bad\u0007name"], "MistakeNames[0]", LabelName.ControlCharactersMessage);
        data.Add(Enumerable.Range(1, 15).Select(i => $"Tag {i}").ToArray(), Enumerable.Range(1, 6).Select(i => $"Mistake {i}").ToArray(), "Labels", JournalMessages.TooManyLabels);
        return data;
    }

    [Theory]
    [MemberData(nameof(BadNames))]
    public async Task Bad_names_and_more_than_20_labels_are_refused_and_nothing_is_saved(string[] tags, string[] mistakes, string field, string message)
    {
        var (app, portfolioId) = Setup();
        var id = await PlannedAsync(app, portfolioId);
        var saves = app.Trades.Saves;

        var error = await FluentActions.Awaiting(() => SetAsync(app, id, tags, mistakes)).Should().ThrowAsync<RequestValidationException>();
        error.Which.Errors[field].Should().Contain(message);
        var create = await FluentActions.Awaiting(() => PlannedAsync(app, portfolioId, tags: tags, mistakes: mistakes)).Should().ThrowAsync<RequestValidationException>();
        create.Which.Errors[field].Should().Contain(message);

        app.Trades.Saves.Should().Be(saves);
        app.Trades.Labels.Should().BeEmpty();
        app.Trades.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task Twenty_labels_are_accepted_and_repeated_names_count_once()
    {
        var (app, portfolioId) = Setup();
        var id = await PlannedAsync(app, portfolioId);
        var tags = Enumerable.Range(1, 15).Select(i => $"Tag {i}").Append("tag 1").ToArray();

        await SetAsync(app, id, tags, Enumerable.Range(1, 5).Select(i => $"Mistake {i}").ToArray());

        (await LabelsOnAsync(app, id)).Should().HaveCount(20);
    }

    [Fact]
    public async Task A_stale_version_is_refused_and_nothing_is_saved()
    {
        var (app, portfolioId) = Setup();
        var id = await PlannedAsync(app, portfolioId);
        var stale = Version(app, id);
        await app.Dispatcher.Send(new UpdateTradeDetailsCommand(id, null, 100m, "ORB", null, null, stale));
        var saves = app.Trades.Saves;

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new SetTradeLabelsCommand(id, ["Breakout"], [], stale)))
            .Should().ThrowAsync<ConcurrencyException>();

        app.Trades.Saves.Should().Be(saves);
        app.Trades.Labels.Should().BeEmpty();
    }

    [Fact]
    public async Task Renaming_shows_on_every_trade_and_a_taken_name_is_refused()
    {
        var (app, portfolioId) = Setup();
        var trades = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            trades.Add(await PlannedAsync(app, portfolioId, tags: ["Breakout", "Earnings"], mistakes: ["Breakouts"]));
        }

        var breakout = app.Trades.Labels.Single(l => l.Name == "Breakout");

        await app.Dispatcher.Send(new RenameLabelCommand(breakout.Id, " Range breakout "));
        foreach (var id in trades)
        {
            (await LabelsOnAsync(app, id)).Should().Contain((LabelKind.Tag, "Range breakout"));
        }

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new RenameLabelCommand(breakout.Id, "earnings")))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("You already have a tag called Earnings.");
        breakout.Name.Should().Be("Range breakout");

        // Same name in another kind, and a case-only change, are fine.
        await app.Dispatcher.Send(new RenameLabelCommand(breakout.Id, "Breakouts"));
        await app.Dispatcher.Send(new RenameLabelCommand(breakout.Id, "BREAKOUTS"));
        breakout.Name.Should().Be("BREAKOUTS");

        var error = await FluentActions.Awaiting(() => app.Dispatcher.Send(new RenameLabelCommand(breakout.Id, "")))
            .Should().ThrowAsync<RequestValidationException>();
        error.Which.Errors["Name"].Should().Contain(LabelName.RequiredMessage);
    }

    [Fact]
    public async Task Deleting_a_label_removes_it_from_every_trade_and_the_list_counts_active_trades()
    {
        var (app, portfolioId) = Setup();
        var trades = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            trades.Add(await PlannedAsync(app, portfolioId, tags: ["Breakout", "Earnings"], mistakes: ["Moved stop"]));
        }

        await app.Dispatcher.Send(new DeleteTradeCommand(trades[2], Version(app, trades[2])));

        var listed = await app.Dispatcher.Send(new ListMyLabelsQuery());
        listed.Select(l => (l.Kind, l.Name, l.TradeCount)).Should().Equal(
            (LabelKind.Tag, "Breakout", 2), (LabelKind.Tag, "Earnings", 2), (LabelKind.Mistake, "Moved stop", 2));
        (await app.Dispatcher.Send(new ListMyLabelsQuery(LabelKind.Mistake))).Should().ContainSingle();

        var breakout = listed[0].Id;
        await app.Dispatcher.Send(new DeleteLabelCommand(breakout));

        app.Trades.Labels.Select(l => l.Name).Should().BeEquivalentTo("Earnings", "Moved stop");
        app.Trades.Items.Should().OnlyContain(t => !t.LabelIds.Contains(breakout), "deleted trades lose the link too");
        (await LabelsOnAsync(app, trades[0])).Should().Equal((LabelKind.Tag, "Earnings"), (LabelKind.Mistake, "Moved stop"));
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new DeleteLabelCommand(breakout)))
            .Should().ThrowAsync<NotFoundException>().WithMessage(JournalMessages.LabelNotFound);
    }

    [Fact]
    public async Task Setups_are_suggested_once_each_ignoring_case()
    {
        var (app, portfolioId) = Setup();
        await PlannedAsync(app, portfolioId, setup: "ORB");
        await PlannedAsync(app, portfolioId, setup: "orb ");
        await PlannedAsync(app, portfolioId, setup: "ORB");
        await PlannedAsync(app, portfolioId, setup: "Breakout");
        await PlannedAsync(app, portfolioId);

        (await app.Dispatcher.Send(new ListMySetupsQuery())).Should().Equal("Breakout", "ORB");
    }

    public static TheoryData<string> Callers => new() { "user", "admin" };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Another_user_cant_reach_a_users_labels_or_label_their_trades(string caller)
    {
        var ownerId = Guid.NewGuid();
        var intruder = caller == "admin" ? FakeCurrentUser.Admin() : FakeCurrentUser.User();
        var app = new AppHarness(intruder);
        var portfolio = app.Portfolios.Seed(ownerId);
        var trade = new Trade(ownerId, portfolio.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(100m), "ORB", null, null, T0);
        var tag = app.Labels.Seed(ownerId, LabelKind.Tag, "Breakout");
        trade.SetLabels([tag], T0);
        app.Trades.Seed(trade);

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new SetTradeLabelsCommand(trade.Id, ["Mine"], [], trade.Version)))
            .Should().ThrowAsync<NotFoundException>();
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new RenameLabelCommand(tag.Id, "Hacked")))
            .Should().ThrowAsync<NotFoundException>();
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new DeleteLabelCommand(tag.Id)))
            .Should().ThrowAsync<NotFoundException>();
        (await app.Dispatcher.Send(new ListMyLabelsQuery())).Should().BeEmpty();
        (await app.Dispatcher.Send(new ListMySetupsQuery())).Should().BeEmpty();
        (await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter(TagIds: [tag.Id])))).Items.Should().BeEmpty();

        // Naming a tag the owner already has creates the caller's own label.
        var mine = app.Portfolios.Seed(intruder.UserId!.Value).Id;
        var id = await PlannedAsync(app, mine, tags: ["Breakout"]);

        app.Trades.Labels.Should().HaveCount(2);
        app.Trades.Items.Single(t => t.Id == id).LabelIds.Should().NotContain(tag.Id);
        tag.Name.Should().Be("Breakout");
        trade.LabelIds.Should().Equal(tag.Id);
        app.Labels.Saves.Should().Be(0);
    }
}
