using System.Diagnostics;
using TradeJournal.Application.Dashboard;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Dashboard;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Tests.Support;
using Xunit.Abstractions;
using static TradeJournal.Infrastructure.Tests.Support.JournalSeed;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Dashboard plan task 6: the query against PostgreSQL (criteria 5, 15, 17, 25 and 26).</summary>
[Collection(PostgresCollection.Name)]
public sealed class DashboardFlowTests(PostgresFixture fixture, ITestOutputHelper output)
{
    private static readonly GetMyDashboardQuery AllTime = new(DashboardPeriod.AllTime, null, "America/New_York");

    [Fact]
    public async Task Two_currencies_end_to_end_and_the_load_writes_no_audit_row()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var usd = await PortfolioAsync(host, owner, "Main", "USD", 10_000m);
        var eur = await PortfolioAsync(host, owner, "Euro", "EUR", 20_000m);
        await TradeAsync(host, owner, usd, exitQuantity: 10m, exitPrice: 130m);
        await TradeAsync(host, owner, usd, exitQuantity: 5m, exitPrice: 110m);
        await TradeAsync(host, owner, eur, exitQuantity: 10m, exitPrice: 90m);
        var auditBefore = (await host.AuditRowsAsync()).Count;

        var dashboard = await SendAsync(host, owner, AllTime);

        dashboard.Portfolios.Select(p => p.Name).Should().Equal("Euro", "Main");
        dashboard.Portfolios[0].Should().BeEquivalentTo(new { CurrencyCode = "EUR", Balance = 19_900m, AllTimeReturnPercent = -0.5m, OpenTrades = 0 });

        // The open trade's partial exit counts in the balance, but not among the closed trades.
        dashboard.Portfolios[1].Should().BeEquivalentTo(new
        {
            CurrencyCode = "USD",
            Balance = 10_350m,
            AllTimeReturnPercent = 3.5m,
            PeriodNetPnl = 300m,
            PeriodTrades = 1,
            OpenTrades = 1,
            ExposurePercent = 5m,
            OpenRisk = 25m,
            OpenRiskPercent = 0.25m,
        });
        dashboard.Totals.PeriodNetPnl.Should().Equal(new CurrencyAmount("EUR", -100m), new CurrencyAmount("USD", 300m));
        dashboard.Totals.Should().BeEquivalentTo(new { PeriodTrades = 2, PeriodWinRate = 50m, OpenTrades = 1 });
        dashboard.OpenPositions.Should().ContainSingle().Which.RealisedNetPnl.Should().Be(50m);
        dashboard.CurrencyCurves.Select(c => c.CurrencyCode).Should().Equal("EUR", "USD");
        dashboard.RecentlyClosed.Should().HaveCount(2);

        // 26: reads aren't audited.
        (await host.AuditRowsAsync()).Should().HaveCount(auditBefore);
    }

    [Fact]
    public async Task Deleted_trades_and_portfolios_and_other_users_are_left_out()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var kept = await PortfolioAsync(host, owner, "Kept");
        var gone = await PortfolioAsync(host, owner, "Gone");
        await TradeAsync(host, owner, kept, exitQuantity: 10m, exitPrice: 110m);
        var deleted = await TradeAsync(host, owner, kept, exitQuantity: 5m, exitPrice: 150m);
        await SendAsync(host, owner, new DeleteTradeCommand(deleted, await VersionAsync(host, owner, deleted)));
        var stored = (await SendAsync(host, owner, new ListMyPortfoliosQuery())).Single(p => p.Id == gone);
        await SendAsync(host, owner, new DeletePortfolioCommand(gone, stored.Version));

        var dashboard = await SendAsync(host, owner, AllTime);

        dashboard.Portfolios.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Name = "Kept", AllTimeNetPnl = 100m, OpenTrades = 0 });
        dashboard.Headline.Trades.Should().Be(1);
        await FluentActions.Awaiting(() => SendAsync(host, owner, AllTime with { PortfolioId = gone })).Should().ThrowAsync<NotFoundException>();

        (await SendAsync(host, admin, AllTime)).Portfolios.Should().BeEmpty();
        await FluentActions.Awaiting(() => SendAsync(host, admin, AllTime with { PortfolioId = kept })).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Criterion_25_5000_trades_with_4_fills_each_load_in_under_2_seconds()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var other = await host.CreateUserAsync("other@example.com", roles: Roles.User);
        var portfolio = await PortfolioAsync(host, owner);
        var start = new DateTimeOffset(2024, 1, 2, 14, 30, 0, TimeSpan.Zero);

        // Seeded without the audit interceptor, which isn't what's being timed.
        await using (var raw = host.RawContext())
        {
            raw.ChangeTracker.AutoDetectChangesEnabled = false;
            for (var i = 0; i < 5_000; i++)
            {
                var opened = start.AddHours(i * 3);
                var trade = new Trade(owner.Id, portfolio, Symbol.Create(i % 2 == 0 ? "AAPL" : "MSFT"), TradeDirection.Long, null, Price.Create(100m), i % 3 == 0 ? "ORB" : "Breakout", null, null, opened);
                trade.AddFill(FillSide.Buy, Quantity.Create(50m), Price.Create(100m), 1m, opened, opened);
                trade.SetInitialStop(Price.Create(95m), opened);
                trade.AddFill(FillSide.Buy, Quantity.Create(50m), Price.Create(101m), 1m, opened.AddMinutes(5), opened.AddMinutes(5));
                trade.AddFill(FillSide.Sell, Quantity.Create(50m), Price.Create(100m + (i % 7) - 3), 1m, opened.AddMinutes(30), opened.AddMinutes(30));

                // One in 50 keeps a share, so there are open positions to work out too.
                trade.AddFill(FillSide.Sell, Quantity.Create(i % 50 == 0 ? 49m : 50m), Price.Create(100m + (i % 5) - 2), 1m, opened.AddMinutes(60), opened.AddMinutes(60));
                raw.Trades.Add(trade);
            }

            raw.ChangeTracker.DetectChanges();
            await raw.SaveChangesAsync();
        }

        // Warm the pipeline up on a user with one trade, so start-up cost isn't counted.
        await TradeAsync(host, other, await PortfolioAsync(host, other), exitQuantity: 10m, exitPrice: 110m);
        await SendAsync(host, other, AllTime);

        var watch = Stopwatch.StartNew();
        var dashboard = await SendAsync(host, owner, AllTime);
        watch.Stop();
        output.WriteLine($"The dashboard for 5,000 trades took {watch.ElapsedMilliseconds} ms.");

        dashboard.Headline.Trades.Should().Be(4_900);
        dashboard.OpenPositionsTotal.Should().Be(100);
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    /// <summary>A long of 10 at 100 with a stop at 95, partly or fully exited; no fees.</summary>
    private static async Task<Guid> TradeAsync(TestHost host, AppUser owner, Guid portfolioId, decimal exitQuantity, decimal exitPrice)
    {
        var opened = DateTimeOffset.UtcNow.AddHours(-2);
        var id = await SendAsync(host, owner, new CreateTradeCommand(
            portfolioId, "AAPL", TradeDirection.Long, null, 100m, 95m, [], null, null, null, new FirstFillInput(10m, 100m, 0m, opened)));
        await SendAsync(host, owner, new AddFillCommand(
            id, FillSide.Sell, exitQuantity, null, exitPrice, 0m, opened.AddHours(1), await VersionAsync(host, owner, id)));
        return id;
    }
}
