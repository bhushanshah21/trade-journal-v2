using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Persistence;
using TradeJournal.Infrastructure.Tests.Support;
using Xunit.Abstractions;
using static TradeJournal.Infrastructure.Tests.Support.JournalSeed;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>
/// Journal plan task 10: audit rows for labels, links and screenshots, the audit viewer, concurrency, rollback and the
/// stats timing (criteria 1, 4, 5, 6, 8, 22, 23, 24, 25).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class JournalAuditTests(PostgresFixture fixture, ITestOutputHelper output)
{
    private static readonly string[] JournalTypes = [nameof(TradeLabel), nameof(TradeLabelLink), nameof(TradeScreenshot)];

    private static Task<List<AuditEntry>> AuditAsync(TestHost host, string correlationId) =>
        host.AuditRowsAsync(q => q.Where(e => e.CorrelationId == correlationId).OrderBy(e => e.Id));

    [Fact]
    public async Task Adding_new_tags_and_a_mistake_audits_each_label_each_link_and_the_trade_in_one_request()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var tradeId = await PlannedAsync(host, owner, await PortfolioAsync(host, owner));

        await SendAsync(host, owner, new SetTradeLabelsCommand(tradeId, ["Breakout", "Earnings"], ["Moved stop"], await VersionAsync(host, owner, tradeId)), "corr-labels");

        var rows = await AuditAsync(host, "corr-labels");
        rows.Should().OnlyContain(r => r.OwnerUserId == owner.Id && r.UserId == owner.Id);
        rows.Select(r => (r.EntityType, r.Action)).Should().BeEquivalentTo(
        [
            (nameof(TradeLabel), AuditAction.Create), (nameof(TradeLabel), AuditAction.Create), (nameof(TradeLabel), AuditAction.Create),
            (nameof(TradeLabelLink), AuditAction.Create), (nameof(TradeLabelLink), AuditAction.Create), (nameof(TradeLabelLink), AuditAction.Create),
            (nameof(Trade), AuditAction.Update),
        ]);
        rows.Where(r => r.EntityType == nameof(TradeLabel)).Select(r => JsonDocument.Parse(r.AfterJson!).RootElement.GetProperty("Name").GetString())
            .Should().BeEquivalentTo("Breakout", "Earnings", "Moved stop");
        rows.Single(r => r.EntityType == nameof(TradeLabel) && r.AfterJson!.Contains("Moved stop", StringComparison.Ordinal))
            .AfterJson.Compact().Should().Contain("\"Kind\":\"Mistake\"");
    }

    [Fact]
    public async Task Renaming_writes_one_update_with_both_names_and_deleting_writes_a_delete_for_each_link_and_the_label()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolio = await PortfolioAsync(host, owner);
        for (var i = 0; i < 3; i++)
        {
            await SendAsync(host, owner, new CreateTradeCommand(portfolio, "AAPL", TradeDirection.Long, null, 100m, 95m, [], null, null, null, null, TagNames: ["Breakout"]));
        }

        var tag = (await SendAsync(host, owner, new ListMyLabelsQuery())).Single();
        tag.TradeCount.Should().Be(3);

        await SendAsync(host, owner, new RenameLabelCommand(tag.Id, "Range breakout"), "corr-rename");
        var rename = (await AuditAsync(host, "corr-rename")).Should().ContainSingle().Subject;
        rename.Should().BeEquivalentTo(new { EntityType = nameof(TradeLabel), Action = AuditAction.Update, OwnerUserId = (Guid?)owner.Id });
        rename.BeforeJson.Compact().Should().Contain("\"Name\":\"Breakout\"");
        rename.AfterJson.Compact().Should().Contain("\"Name\":\"Range breakout\"");

        await SendAsync(host, owner, new DeleteLabelCommand(tag.Id), "corr-delete");
        var deletes = await AuditAsync(host, "corr-delete");
        deletes.Should().OnlyContain(r => r.Action == AuditAction.Delete && r.OwnerUserId == owner.Id);
        deletes.Select(r => r.EntityType).Should().BeEquivalentTo(nameof(TradeLabelLink), nameof(TradeLabelLink), nameof(TradeLabelLink), nameof(TradeLabel));
    }

    [Fact]
    public async Task Screenshot_changes_are_audited_with_metadata_only_and_the_admin_sees_no_image_data()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var tradeId = await PlannedAsync(host, owner, await PortfolioAsync(host, owner));
        var png = Png(2 * 1024 * 1024);

        var first = await SendAsync(host, owner, new AddScreenshotCommand(tradeId, new MemoryStream(png), png.Length, "Entry", await VersionAsync(host, owner, tradeId)), "corr-add");
        var second = await SendAsync(host, owner, new AddScreenshotCommand(tradeId, new MemoryStream(png), png.Length, null, await VersionAsync(host, owner, tradeId)));

        var add = await AuditAsync(host, "corr-add");
        add.Select(r => (r.EntityType, r.Action)).Should().BeEquivalentTo([(nameof(TradeScreenshot), AuditAction.Create), (nameof(Trade), AuditAction.Update)]);
        var created = JsonDocument.Parse(add.Single(r => r.EntityType == nameof(TradeScreenshot)).AfterJson!).RootElement;
        created.GetProperty("Format").GetString().Should().Be("Png");
        created.GetProperty("SizeBytes").GetInt32().Should().Be(png.Length);
        created.GetProperty("Sha256").GetString().Should().Be(Convert.ToHexStringLower(SHA256.HashData(png)));
        created.GetProperty("Caption").GetString().Should().Be("Entry");
        created.TryGetProperty("Bytes", out _).Should().BeFalse();

        await SendAsync(host, owner, new UpdateScreenshotCaptionCommand(tradeId, first, "Entry, 5 minute", await VersionAsync(host, owner, tradeId)), "corr-caption");
        await SendAsync(host, owner, new MoveScreenshotCommand(tradeId, second, 0, await VersionAsync(host, owner, tradeId)), "corr-move");
        await SendAsync(host, owner, new DeleteScreenshotCommand(tradeId, first, await VersionAsync(host, owner, tradeId)), "corr-delete");

        var caption = (await AuditAsync(host, "corr-caption")).Single(r => r.EntityType == nameof(TradeScreenshot));
        caption.Action.Should().Be(AuditAction.Update);
        caption.AfterJson.Should().Contain("Entry, 5 minute");
        (await AuditAsync(host, "corr-move")).Where(r => r.EntityType == nameof(TradeScreenshot)).Should().HaveCount(2).And.OnlyContain(r => r.Action == AuditAction.Update);
        (await AuditAsync(host, "corr-delete")).Select(r => (r.EntityType, r.Action)).Should().BeEquivalentTo(
            [(nameof(TradeScreenshot), AuditAction.Delete), (nameof(Trade), AuditAction.Update)]);

        // No audit row holds image data, and the bytes table is never audited.
        var all = await host.AuditRowsAsync();
        all.Should().NotContain(r => r.EntityType == nameof(TradeScreenshotContent));
        all.Should().OnlyContain(r => (r.AfterJson ?? string.Empty).Length < 4_000 && (r.BeforeJson ?? string.Empty).Length < 4_000);

        // The admin sees names and metadata while the owner hides amounts; money redaction elsewhere is unchanged.
        await SendAsync(host, owner, new SetTradeLabelsCommand(tradeId, ["Breakout"], [], await VersionAsync(host, owner, tradeId)));
        await SendAsync(host, owner, new SetHideDollarAmountsCommand(true));
        var shots = (await SendAsync(host, admin, new GetAuditEntriesQuery(new AuditEntryFilter(EntityType: nameof(TradeScreenshot)), 0, 100))).Items;
        shots.Should().NotBeEmpty().And.OnlyContain(e => !e.MoneyRedacted);
        shots.Single(e => e.Action == AuditAction.Create && e.EntityKey!.Contains(first.ToString(), StringComparison.Ordinal)).AfterJson.Should().Contain("\"Caption\"");
        var label = (await SendAsync(host, admin, new GetAuditEntriesQuery(new AuditEntryFilter(EntityType: nameof(TradeLabel))))).Items.Should().ContainSingle().Subject;
        label.AfterJson.Should().Contain("Breakout");

        (await SendAsync(host, admin, new GetAuditEntityTypesQuery())).Should().Contain(JournalTypes).And.NotContain(nameof(TradeScreenshotContent));
    }

    [Fact]
    public async Task The_audit_viewer_lists_the_journal_entity_types_before_any_row_exists()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var admin = await host.CreateAdminAsync("admin@example.com");

        (await SendAsync(host, admin, new GetAuditEntityTypesQuery())).Should().Contain(JournalTypes).And.NotContain(nameof(TradeScreenshotContent));
    }

    [Fact]
    public async Task Two_tabs_changing_labels_or_screenshots_on_the_same_version_the_second_is_refused()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var tradeId = await PlannedAsync(host, owner, await PortfolioAsync(host, owner));
        var loaded = await VersionAsync(host, owner, tradeId);
        var png = Png(1000);

        await SendAsync(host, owner, new SetTradeLabelsCommand(tradeId, ["Breakout"], [], loaded));
        await FluentActions.Awaiting(() => SendAsync(host, owner, new SetTradeLabelsCommand(tradeId, ["Earnings"], [], loaded)))
            .Should().ThrowAsync<ConcurrencyException>().WithMessage("This trade was changed somewhere else. Reload and try again.");
        await FluentActions.Awaiting(() => SendAsync(host, owner, new AddScreenshotCommand(tradeId, new MemoryStream(png), png.Length, null, loaded)))
            .Should().ThrowAsync<ConcurrencyException>();

        await using var raw = host.RawContext();
        (await raw.TradeLabels.Select(l => l.Name).ToListAsync()).Should().Equal("Breakout");
        (await raw.TradeScreenshotContents.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_label_or_screenshot_change_between_load_and_save_is_caught_by_the_trade_row_version()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var tradeId = await PlannedAsync(host, owner, await PortfolioAsync(host, owner));
        var now = DateTimeOffset.UtcNow;
        var png = Png(1000);

        await using var first = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User));
        await using var second = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User));
        var repoOne = first.ServiceProvider.GetRequiredService<ITradeRepository>();
        var repoTwo = second.ServiceProvider.GetRequiredService<ITradeRepository>();
        var one = (await repoOne.GetForUpdateAsync(tradeId, owner.Id, false, default))!;
        var two = (await repoTwo.GetForUpdateAsync(tradeId, owner.Id, false, default))!;

        var tag = new TradeLabel(owner.Id, LabelKind.Tag, LabelName.Create("Breakout"), now);
        repoOne.AddLabels([tag]);
        one.SetLabels([tag], now);
        await repoOne.SaveChangesAsync(default);

        var shot = two.AddScreenshot(ScreenshotFormat.Png, png.Length, Convert.ToHexStringLower(SHA256.HashData(png)), null, now);
        repoTwo.AddScreenshotContent(new TradeScreenshotContent(shot, png));
        var act = () => repoTwo.SaveChangesAsync(default);

        await act.Should().ThrowAsync<ConcurrencyException>();
        await using var raw = host.RawContext();
        (await raw.TradeScreenshots.CountAsync()).Should().Be(0);
        (await raw.TradeScreenshotContents.CountAsync()).Should().Be(0);
        (await raw.TradeLabelLinks.CountAsync()).Should().Be(1);
        (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(TradeScreenshot)))).Should().BeEmpty();
    }

    [Fact]
    public async Task A_failure_later_in_the_same_save_rolls_back_labels_screenshots_bytes_and_their_audit_rows()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var tradeId = await PlannedAsync(host, owner, await PortfolioAsync(host, owner));
        var auditBefore = (await host.AuditRowsAsync()).Count;
        var png = Png(1000);

        await using (var scope = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User)))
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var context = await factory.CreateDbContextAsync();
            var trade = await context.Trades.Include(t => t.LabelLinks).Include(t => t.Screenshots).SingleAsync(t => t.Id == tradeId);
            var now = DateTimeOffset.UtcNow;
            var tag = new TradeLabel(owner.Id, LabelKind.Tag, LabelName.Create("Breakout"), now);
            context.TradeLabels.Add(tag);
            trade.SetLabels([tag], now);
            var shot = trade.AddScreenshot(ScreenshotFormat.Png, png.Length, Convert.ToHexStringLower(SHA256.HashData(png)), null, now);
            context.TradeScreenshotContents.Add(new TradeScreenshotContent(shot, png));

            // A trade in a portfolio that doesn't exist fails the foreign key at the end of the same save.
            context.Trades.Add(new Trade(owner.Id, Guid.NewGuid(), Symbol.Create("MSFT"), TradeDirection.Long, null, null, null, null, null, now));

            var act = () => context.SaveChangesAsync();
            await act.Should().ThrowAsync<DbUpdateException>();
        }

        await using var raw = host.RawContext();
        (await raw.TradeLabels.CountAsync()).Should().Be(0);
        (await raw.TradeLabelLinks.CountAsync()).Should().Be(0);
        (await raw.TradeScreenshots.CountAsync()).Should().Be(0);
        (await raw.TradeScreenshotContents.CountAsync()).Should().Be(0);
        (await host.AuditRowsAsync()).Should().HaveCount(auditBefore);
    }

    [Fact]
    public async Task Stats_for_5000_closed_trades_with_4_fills_each_load_in_under_2_seconds()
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
                trade.AddFill(FillSide.Sell, Quantity.Create(50m), Price.Create(100m + (i % 5) - 2), 1m, opened.AddMinutes(60), opened.AddMinutes(60));
                raw.Trades.Add(trade);
            }

            raw.ChangeTracker.DetectChanges();
            await raw.SaveChangesAsync();
        }

        // Warm the pipeline up on an empty user, so start-up cost isn't counted.
        await SendAsync(host, other, new GetMyJournalStatsQuery(new JournalFilter(), "America/New_York"));

        var watch = Stopwatch.StartNew();
        var stats = await SendAsync(host, owner, new GetMyJournalStatsQuery(new JournalFilter(), "America/New_York"));
        watch.Stop();
        output.WriteLine($"Stats for 5,000 trades took {watch.ElapsedMilliseconds} ms.");

        stats.Trades.Should().Be(5_000);
        stats.TradesWithR.Should().Be(5_000);
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    private static byte[] Png(int size)
    {
        var bytes = RandomNumberGenerator.GetBytes(size);
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        return bytes;
    }
}
