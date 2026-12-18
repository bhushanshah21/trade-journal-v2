using System.Collections;
using System.Reflection;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests;

/// <summary>
/// QA guard for criterion 20: walks every number in the stats and journal card DTOs and checks that, with hide-$ on, the
/// only numbers left are counts, %, R and ratios. A new money field added later without hiding fails here.
/// </summary>
public sealed class JournalHiddenAmountsQaTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);

    /// <summary>The decimal figures the plan keeps visible while amounts are hidden (counts are ints and always show).</summary>
    private static readonly HashSet<string> NotMoney =
    [
        "WinRate", "ProfitFactor",
        "AverageWinPercent", "AverageLossPercent", "LargestWinPercent", "LargestLossPercent", "AveragePnlPercent", "AccountPercent", "PnlPercent",
        "LargestWinR", "LargestLossR", "AverageR", "MedianR", "ExpectancyR", "TotalR", "MaxDrawdownR", "RMultiple",
        "RBucket.From", "RBucket.To", "RCurve.Value",
    ];

    private readonly Guid _me = Guid.NewGuid();

    [Fact]
    public async Task With_amounts_hidden_the_stats_carry_no_money_figure_in_any_currency_or_breakdown()
    {
        var app = await SeedAsync(hide: true);

        var stats = await app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(), "Europe/Berlin"));

        stats.Trades.Should().Be(4);
        var leaks = MoneyLeaks(stats, nameof(JournalStatsDto)).ToList();
        leaks.Should().BeEmpty("with hide-$ on, every money figure must be null or empty, but these carry a value");

        // The figures that stay visible are really there.
        stats.WinRate.Should().Be(50m);
        stats.TotalR.Should().NotBeNull();
        stats.RCurve.Should().HaveCount(4);
        stats.CurrencyTotals.Select(c => c.CurrencyCode).Should().Equal("EUR", "USD");
        stats.CurrencyTotals.Should().OnlyContain(c => c.ProfitFactor != null && c.Curve.Count == 0);
        stats.Breakdowns[Domain.Journal.JournalBreakdownKind.Portfolio].Should().HaveCount(2).And.OnlyContain(r => r.AccountPercent != null);
    }

    [Fact]
    public async Task With_amounts_shown_the_same_walk_finds_the_money_figures()
    {
        // Proves the walk above looks at the money fields: with hiding off they all carry values.
        var app = await SeedAsync(hide: false);

        var stats = await app.Dispatcher.Send(new GetMyJournalStatsQuery(new JournalFilter(), "UTC"));

        var found = MoneyLeaks(stats, nameof(JournalStatsDto)).ToList();
        found.Should().Contain(p => p.EndsWith(".NetPnl", StringComparison.Ordinal));
        found.Should().Contain(p => p.EndsWith(".Fees", StringComparison.Ordinal));
        found.Should().Contain(p => p.EndsWith(".LargestLoss", StringComparison.Ordinal));
        found.Should().Contain(p => p.Contains(".Curve", StringComparison.Ordinal));
        found.Should().Contain(p => p.Contains("Breakdowns", StringComparison.Ordinal) && p.Contains("NetPnl", StringComparison.Ordinal));
    }

    [Fact]
    public async Task With_amounts_hidden_journal_cards_and_grid_rows_carry_no_money_figure()
    {
        var app = await SeedAsync(hide: true);

        var cards = await app.Dispatcher.Send(new ListMyJournalQuery(new JournalFilter()));
        var rows = await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter()));

        cards.Items.Should().HaveCount(4);
        cards.Items.SelectMany((c, i) => MoneyLeaks(c, $"card[{i}]")).Should().BeEmpty();
        cards.Items.Should().OnlyContain(c => c.PnlPercent != null && c.RMultiple != null && c.ScreenshotsDeferred);
        rows.Items.Should().OnlyContain(r => r.Metrics.NetPnl == null && r.Metrics.TotalFees == null && r.ScreenshotsDeferred);
    }

    private async Task<AppHarness> SeedAsync(bool hide)
    {
        var app = new AppHarness(FakeCurrentUser.User(_me));
        app.Preferences.Hide[_me] = hide;
        var usd = app.Portfolios.Seed(_me, "US account", 25_000m, "USD").Id;
        var eur = app.Portfolios.Seed(_me, "EU account", 10_000m, "EUR").Id;
        await ClosedAsync(app, usd, 0, 120m, ["Breakout"]);
        await ClosedAsync(app, usd, 1, 95m, ["Breakout", "Earnings"]);
        await ClosedAsync(app, eur, 2, 110m, []);
        await ClosedAsync(app, eur, 3, 92m, ["Earnings"]);
        return app;
    }

    /// <summary>A long of 10 at 100 with a stop at 90 and fees of 1.25 on each fill, closed at <paramref name="exit"/>.</summary>
    private static async Task ClosedAsync(AppHarness app, Guid portfolioId, int day, decimal exit, IReadOnlyList<string> tags)
    {
        var closedAt = T0.AddDays(day);
        var id = await app.Dispatcher.Send(new CreateTradeCommand(
            portfolioId, "AAPL", TradeDirection.Long, null, 100m, 90m, [], "ORB", null, 3, new FirstFillInput(10m, 100m, 1.25m, closedAt.AddHours(-2)), TagNames: tags));
        var version = app.Trades.Items.Single(t => t.Id == id).Version;
        await app.Dispatcher.Send(new AddFillCommand(id, FillSide.Sell, 10m, null, exit, 1.25m, closedAt, version));
    }

    /// <summary>The paths of decimal values (and curve points) that are set and aren't on the visible list.</summary>
    private static IEnumerable<string> MoneyLeaks(object? value, string path)
    {
        switch (value)
        {
            case null or string or bool or int or long or Guid or DateTimeOffset or TimeSpan or Enum:
                yield break;
            case decimal:
                if (!IsVisible(path))
                {
                    yield return path;
                }

                yield break;
            case IDictionary dictionary:
                foreach (DictionaryEntry entry in dictionary)
                {
                    foreach (var leak in MoneyLeaks(entry.Value, $"{path}[{entry.Key}]"))
                    {
                        yield return leak;
                    }
                }

                yield break;
            case IEnumerable items:
                var i = 0;
                foreach (var item in items)
                {
                    foreach (var leak in MoneyLeaks(item, $"{path}[{i++}]"))
                    {
                        yield return leak;
                    }
                }

                yield break;
        }

        foreach (var property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0))
        {
            var name = $"{path}.{property.Name}";
            var child = property.GetValue(value);
            var label = value.GetType().Name + "." + property.Name;
            if (child is decimal && (NotMoney.Contains(property.Name) || NotMoney.Contains(label) || (path.Contains(".RCurve", StringComparison.Ordinal) && property.Name == "Value")))
            {
                continue;
            }

            foreach (var leak in MoneyLeaks(child, name))
            {
                yield return leak;
            }
        }
    }

    private static bool IsVisible(string path) => NotMoney.Any(n => path.EndsWith("." + n, StringComparison.Ordinal));
}
