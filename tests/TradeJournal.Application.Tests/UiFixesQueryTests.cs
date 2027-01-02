using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests;

/// <summary>UI fixes plan: the effective style in the DTOs (12), largest win and loss naming one trade each (9) and the new trade form's portfolio (18).</summary>
public sealed class UiFixesQueryTests
{
    /// <summary>2026-12-28 10:00 in New York.</summary>
    private static readonly DateTimeOffset Opened = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    private readonly Guid _me = Guid.NewGuid();

    private (AppHarness App, Guid PortfolioId) Setup()
    {
        var app = new AppHarness(FakeCurrentUser.User(_me));
        app.Clock.UtcNow = new DateTimeOffset(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
        var portfolio = app.Portfolios.Seed(_me, "Main", 25_000m);
        return (app, portfolio.Id);
    }

    private Trade Seed(AppHarness app, Guid portfolioId, string symbol, DateTimeOffset at, TradeStyle? style = null, decimal? exit = null, decimal stop = 95m)
    {
        var trade = new Trade(_me, portfolioId, Symbol.Create(symbol), TradeDirection.Long, style, null, null, null, null, at);
        trade.AddFill(FillSide.Buy, Quantity.Create(10), Price.Create(100m), 0m, at, at);
        trade.SetInitialStop(Price.Create(stop), at);
        if (exit is { } price)
        {
            trade.AddFill(FillSide.Sell, Quantity.Create(10), Price.Create(price), 0m, at.AddHours(1), at.AddHours(1));
        }

        return app.Trades.Seed(trade);
    }

    [Fact]
    public async Task Criterion_12_an_open_trade_held_overnight_shows_swing_in_the_list_and_on_its_page_and_nothing_is_stored()
    {
        var (app, portfolioId) = Setup();
        var held = Seed(app, portfolioId, "MSFT", Opened);
        var byHand = Seed(app, portfolioId, "AAPL", Opened, style: TradeStyle.Day);

        var list = await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter()));
        var detail = await app.Dispatcher.Send(new GetMyTradeQuery(held.Id));

        list.Items.Single(t => t.Id == held.Id).Style.Should().Be(TradeStyle.Swing);
        list.Items.Single(t => t.Id == byHand.Id).Style.Should().Be(TradeStyle.Day, "a style set by hand is shown as set");
        detail.Style.Should().Be(TradeStyle.Swing);
        detail.StyleSetByUser.Should().BeFalse();
        held.Style.Should().Be(TradeStyle.Day, "the stored style only changes when the trade closes");
    }

    [Fact]
    public async Task Criterion_9_largest_win_by_r_and_by_percent_each_name_their_own_trade()
    {
        var (app, portfolioId) = Setup();
        Seed(app, portfolioId, "TSLA", Opened, exit: 110m, stop: 90m); // +10%, 1R
        Seed(app, portfolioId, "NVDA", Opened, exit: 104m, stop: 99m); // +4%, 4R

        var stats = await app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(), "America/New_York"));

        stats.LargestWinR.Should().Be(4m);
        stats.LargestWinRTrade.Should().Be("NVDA");
        stats.LargestWinPercent.Should().Be(10m);
        stats.LargestWinPercentTrade.Should().Be("TSLA");
        stats.LargestLossRTrade.Should().BeNull();
    }

    [Fact]
    public async Task Criterion_18_the_form_picks_the_portfolio_of_the_most_recent_trade()
    {
        var (app, first) = Setup();
        var second = app.Portfolios.Seed(_me, "Second", 10_000m).Id;
        Seed(app, first, "MSFT", Opened);
        Seed(app, second, "AAPL", Opened.AddDays(1));

        var options = await app.Dispatcher.Send(new GetTradeFormOptionsQuery());

        options.LastUsedPortfolioId.Should().Be(second);
    }
}
