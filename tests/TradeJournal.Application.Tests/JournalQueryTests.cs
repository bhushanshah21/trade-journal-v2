using System.Security.Cryptography;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests;

/// <summary>Journal plan task 9: <see cref="GetMyJournalStatsQuery"/> and <see cref="ListMyJournalQuery"/> with hide-$ (criteria 9, 13, 14, 17, 19, 20, 21).</summary>
public sealed class JournalQueryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);

    private readonly Guid _me = Guid.NewGuid();

    private (AppHarness App, Guid PortfolioId) Setup(bool hide = false)
    {
        var app = new AppHarness(FakeCurrentUser.User(_me));
        app.Preferences.Hide[_me] = hide;
        return (app, app.Portfolios.Seed(_me, "Main", 25_000m, "USD").Id);
    }

    private static uint Version(AppHarness app, Guid id) => app.Trades.Items.Single(t => t.Id == id).Version;

    /// <summary>A long of 10 at 100 with a stop at 90 (1 R = $100), closed at <paramref name="exit"/> when given.</summary>
    private static async Task<Guid> TradeAsync(
        AppHarness app, Guid portfolioId, DateTimeOffset closedAt, decimal? exit, IReadOnlyList<string>? tags = null, string? notes = null)
    {
        var id = await app.Dispatcher.Send(new CreateTradeCommand(
            portfolioId, "AAPL", TradeDirection.Long, null, 100m, 90m, [], "ORB", notes, 4, new FirstFillInput(10m, 100m, 0m, closedAt.AddHours(-2)), TagNames: tags));
        if (exit is { } price)
        {
            await app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, 10m, null, price, 0m, closedAt, Version(app, id)));
        }

        return id;
    }

    /// <summary>Criteria 13 and 14: net P&amp;L +200, +100, 0, -50 and -150 by close time (R 2, 1, 0, -0.5, -1.5).</summary>
    private static async Task FiveClosedAsync(AppHarness app, Guid portfolioId)
    {
        decimal[] exits = [120m, 110m, 100m, 95m, 85m];
        for (var i = 0; i < exits.Length; i++)
        {
            await TradeAsync(app, portfolioId, T0.AddDays(i), exits[i], tags: i < 2 ? ["Breakout", "Earnings"] : ["Breakout"]);
        }
    }

    [Fact]
    public async Task The_headline_stats_match_the_worked_example()
    {
        var (app, portfolioId) = Setup();
        await FiveClosedAsync(app, portfolioId);

        var stats = await app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(), "UTC"));

        stats.Should().BeEquivalentTo(new
        {
            AmountsHidden = false,
            Trades = 5,
            Wins = 2,
            Losses = 2,
            Breakevens = 1,
            WinRate = 40m,
            ProfitFactor = 1.5m,
            AverageR = 0.2m,
            MedianR = 0m,
            TotalR = 1.0m,
            ExpectancyR = 0.2m,
            LongestWinStreak = 2,
            LongestLossStreak = 2,
            MaxDrawdownR = 2.0m,
            AccountPercent = 0.4m,
        });
        var usd = stats.CurrencyTotals.Should().ContainSingle().Subject;
        usd.Should().BeEquivalentTo(new { CurrencyCode = "USD", NetPnl = 100m, Fees = 0m, AverageWin = 150m, AverageLoss = -100m, LargestWin = 200m, LargestLoss = -150m, ProfitFactor = 1.5m });
        usd.Curve.Select(p => p.Value).Should().Equal(200m, 300m, 300m, 250m, 100m);
        stats.RCurve.Select(p => p.Value).Should().Equal(2m, 3m, 3m, 2.5m, 1m);

        // A trade with two tags counts once under each (criterion 19).
        stats.Breakdowns[JournalBreakdownKind.Tag].Select(r => (r.Label, r.Trades)).Should().Equal(("Breakout", 5), ("Earnings", 2));
        stats.Breakdowns[JournalBreakdownKind.Setup].Should().ContainSingle().Which.NetPnl.Should().Equal(new CurrencyAmount("USD", 100m));
    }

    [Fact]
    public async Task Hidden_amounts_null_every_dollar_figure_and_keep_the_rest()
    {
        var (app, portfolioId) = Setup(hide: true);
        await FiveClosedAsync(app, portfolioId);

        var stats = await app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(), null));

        stats.AmountsHidden.Should().BeTrue();
        var usd = stats.CurrencyTotals.Should().ContainSingle().Subject;
        usd.Should().BeEquivalentTo(new
        {
            Trades = 5,
            Wins = 2,
            Losses = 2,
            NetPnl = (decimal?)null,
            Fees = (decimal?)null,
            AverageWin = (decimal?)null,
            AverageLoss = (decimal?)null,
            LargestWin = (decimal?)null,
            LargestLoss = (decimal?)null,
            ProfitFactor = 1.5m,
        });
        usd.Curve.Should().BeEmpty();
        stats.Breakdowns.Values.SelectMany(rows => rows).Should().OnlyContain(r => r.NetPnl.Count == 0);
        stats.Should().BeEquivalentTo(new { WinRate = 40m, ProfitFactor = 1.5m, TotalR = 1.0m, MaxDrawdownR = 2.0m, AccountPercent = 0.4m, AverageWinPercent = 15m });
        stats.RCurve.Should().HaveCount(5);
        stats.Breakdowns[JournalBreakdownKind.Portfolio].Should().ContainSingle().Which.AccountPercent.Should().Be(0.4m);
    }

    [Fact]
    public async Task Open_planned_and_deleted_trades_are_left_out_and_the_filter_applies()
    {
        var (app, portfolioId) = Setup();
        await FiveClosedAsync(app, portfolioId);
        await TradeAsync(app, portfolioId, T0, exit: null);
        await app.Dispatcher.Send(new CreateTradeCommand(portfolioId, "MSFT", TradeDirection.Long, null, 100m, 90m, [], null, null, null, null));
        var deleted = await TradeAsync(app, portfolioId, T0, exit: 200m);
        await app.Dispatcher.Send(new DeleteTradeCommand(deleted, Version(app, deleted)));

        var all = await app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(IncludeDeleted: true), "UTC"));
        all.Should().BeEquivalentTo(new { Trades = 5, OpenTradesLeftOut = 1, PlannedTradesLeftOut = 1 });

        var wins = await app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(Outcome: TradeOutcome.Win), "UTC"));
        wins.Should().BeEquivalentTo(new { Trades = 2, Wins = 2, TotalR = 3m, OpenTradesLeftOut = 0 });

        var earnings = app.Trades.Labels.Single(l => l.Name == "Earnings");
        (await app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(TagIds: [earnings.Id]), "UTC"))).Trades.Should().Be(2);
    }

    [Theory]
    [InlineData("America/New_York", "2026-11", "Nov 2026")]
    [InlineData("UTC", "2026-12", "Dec 2026")]
    [InlineData("Not/A_Zone", "2026-12", "Dec 2026")]
    [InlineData(null, "2026-12", "Dec 2026")]
    public async Task Month_breakdowns_use_the_users_time_zone_and_an_unknown_one_falls_back_to_utc(string? timeZone, string key, string label)
    {
        var (app, portfolioId) = Setup();
        await TradeAsync(app, portfolioId, T0, exit: 110m); // 03:00 UTC on 1 Dec is 22:00 on 30 Nov in New York

        var stats = await app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(), timeZone));

        stats.Breakdowns[JournalBreakdownKind.Month].Should().ContainSingle().Which.Should().Match<BreakdownRowDto>(r => r.Key == key && r.Label == label);
    }

    [Fact]
    public async Task No_trades_give_empty_stats_without_errors()
    {
        var (app, _) = Setup();

        var stats = await app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(), "UTC"));

        stats.Should().BeEquivalentTo(new { Trades = 0, WinRate = (decimal?)null, ProfitFactor = (decimal?)null, AverageR = (decimal?)null });
        stats.CurrencyTotals.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Journal_cards_show_labels_notes_and_the_first_screenshot_and_hide_dollars_when_asked(bool hide)
    {
        var (app, portfolioId) = Setup(hide);
        var id = await TradeAsync(app, portfolioId, T0, exit: 120m, tags: ["Breakout"], notes: "Line one\nLine two\nLine three\nLine four");
        var png = RandomNumberGenerator.GetBytes(100);
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(png, 0);
        var shot = await app.Dispatcher.Send(new AddScreenshotCommand(id, new MemoryStream(png), png.Length, "Entry", Version(app, id)));
        await app.Dispatcher.Send(new AddScreenshotCommand(id, new MemoryStream(png), png.Length, null, Version(app, id)));

        var page = await app.Dispatcher.Send(new ListMyJournalQuery(new JournalFilter()));

        page.PageSize.Should().Be(20);
        var card = page.Items.Should().ContainSingle().Subject;
        card.Should().BeEquivalentTo(new
        {
            Id = id,
            DisplayName = "AAPL",
            Status = TradeStatus.Closed,
            Setup = "ORB",
            Rating = 4,
            RMultiple = 2m,
            PnlPercent = 20m,
            NetPnl = hide ? (decimal?)null : 200m,
            NotesExcerpt = "Line one\nLine two\nLine three\u2026",
            ScreenshotCount = 2,
            ScreenshotsDeferred = hide,
            AmountsHidden = hide,
        });
        card.Labels.Select(l => l.Name).Should().Equal("Breakout");
        card.FirstScreenshot!.Id.Should().Be(shot);
        card.FirstScreenshot.Caption.Should().Be("Entry");
    }

    [Fact]
    public async Task Journal_cards_page_and_sort_by_the_filter()
    {
        var (app, portfolioId) = Setup();
        await FiveClosedAsync(app, portfolioId);

        var byR = await app.Dispatcher.Send(new ListMyJournalQuery(new JournalFilter(Sort: JournalSort.RDesc), 0, 2));
        byR.TotalCount.Should().Be(5);
        byR.Items.Select(c => c.RMultiple).Should().Equal(2m, 1m);

        var newest = await app.Dispatcher.Send(new ListMyJournalQuery(new JournalFilter(), 2, 2));
        newest.Items.Select(c => c.RMultiple).Should().Equal(2m);

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new ListMyJournalQuery(new JournalFilter(), 0, 101)))
            .Should().ThrowAsync<RequestValidationException>();
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(Rating: 0), "UTC")))
            .Should().ThrowAsync<RequestValidationException>();
    }

    public static TheoryData<string> Callers => new() { "user", "admin" };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Another_users_trades_never_reach_the_journal_or_stats(string caller)
    {
        var ownerId = Guid.NewGuid();
        var intruder = caller == "admin" ? FakeCurrentUser.Admin() : FakeCurrentUser.User();
        var app = new AppHarness(intruder);
        var portfolio = app.Portfolios.Seed(ownerId);
        var trade = new Trade(ownerId, portfolio.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(100m), null, null, null, T0);
        trade.AddFill(FillSide.Buy, Quantity.Create(10m), Price.Create(100m), 0m, T0, T0);
        trade.AddFill(FillSide.Sell, Quantity.Create(10m), Price.Create(110m), 0m, T0.AddHours(1), T0.AddHours(1));
        app.Trades.Seed(trade);

        (await app.Dispatcher.Send(new ListMyJournalQuery(new JournalFilter(PortfolioId: portfolio.Id)))).Items.Should().BeEmpty();
        var stats = await app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(PortfolioId: portfolio.Id), "UTC"));
        stats.Trades.Should().Be(0);
        stats.CurrencyTotals.Should().BeEmpty();
    }
}
