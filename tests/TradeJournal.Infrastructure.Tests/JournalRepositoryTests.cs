using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Tests.Support;
using static TradeJournal.Infrastructure.Tests.Support.JournalSeed;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Journal plan task 5: the label repository, and trade loads with labels and screenshot metadata but never the bytes (criteria 2, 4, 5, 6, 9).</summary>
[Collection(PostgresCollection.Name)]
public sealed class JournalRepositoryTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Labels_are_stored_listed_with_counts_and_found_by_normalized_name_for_their_owner_only()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("a@example.com", roles: Roles.User);
        var b = await host.CreateUserAsync("b@example.com", roles: Roles.User);
        var portfolio = await PortfolioAsync(host, a);
        var first = await PlannedAsync(host, a, portfolio);
        var second = await PlannedAsync(host, a, portfolio);
        var deleted = await PlannedAsync(host, a, portfolio);

        var breakout = new TradeLabel(a.Id, LabelKind.Tag, LabelName.Create("Breakout"), T0);
        var moved = new TradeLabel(a.Id, LabelKind.Mistake, LabelName.Create("Moved stop"), T0);
        var theirs = new TradeLabel(b.Id, LabelKind.Tag, LabelName.Create("Breakout"), T0);
        await AddLabelAsync(host, a.Id, breakout);
        await AddLabelAsync(host, a.Id, moved);
        await AddLabelAsync(host, b.Id, theirs);
        foreach (var id in new[] { first, second, deleted })
        {
            await SetLabelsAsync(host, a.Id, id, breakout);
        }

        await SendAsync(host, a, new DeleteTradeCommand(deleted, await VersionAsync(host, a, deleted)));

        await using var scope = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.User));
        var labels = scope.ServiceProvider.GetRequiredService<ITradeLabelRepository>();

        var all = await labels.ListForOwnerAsync(a.Id, null, default);
        all.Select(u => (u.Label.Name, u.Label.Kind, u.TradeCount)).Should().Equal(("Breakout", LabelKind.Tag, 2), ("Moved stop", LabelKind.Mistake, 0));
        (await labels.ListForOwnerAsync(a.Id, LabelKind.Mistake, default)).Should().ContainSingle().Which.Label.Id.Should().Be(moved.Id);
        (await labels.GetForOwnerAsync([breakout.Id, theirs.Id], a.Id, default)).Select(l => l.Id).Should().Equal(breakout.Id);
        (await labels.FindByNameAsync(a.Id, LabelKind.Tag, LabelName.Normalize(" breakout "), default))!.Id.Should().Be(breakout.Id);
        (await labels.FindByNameAsync(a.Id, LabelKind.Mistake, "BREAKOUT", default)).Should().BeNull();
        (await labels.FindByNamesAsync(b.Id, LabelKind.Tag, ["BREAKOUT", "MOVED STOP"], default)).Select(l => l.Id).Should().Equal(theirs.Id);
        (await labels.GetForUpdateAsync(breakout.Id, b.Id, default)).Should().BeNull();
    }

    [Fact]
    public async Task A_name_taken_for_that_kind_is_refused_by_the_database_with_a_plain_message()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("a@example.com", roles: Roles.User);
        await AddLabelAsync(host, a.Id, new TradeLabel(a.Id, LabelKind.Tag, LabelName.Create("Breakout"), T0));

        var act = () => AddLabelAsync(host, a.Id, new TradeLabel(a.Id, LabelKind.Tag, LabelName.Create("BREAKOUT"), T0));

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("You already have a tag called BREAKOUT.");
    }

    [Fact]
    public async Task Removing_a_label_removes_its_links_from_every_trade_including_deleted_ones()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("a@example.com", roles: Roles.User);
        var portfolio = await PortfolioAsync(host, a);
        var kept = await PlannedAsync(host, a, portfolio);
        var deleted = await PlannedAsync(host, a, portfolio);
        var tag = new TradeLabel(a.Id, LabelKind.Tag, LabelName.Create("Breakout"), T0);
        await AddLabelAsync(host, a.Id, tag);
        await SetLabelsAsync(host, a.Id, kept, tag);
        await SetLabelsAsync(host, a.Id, deleted, tag);
        await SendAsync(host, a, new DeleteTradeCommand(deleted, await VersionAsync(host, a, deleted)));

        await using (var scope = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.User)))
        {
            var labels = scope.ServiceProvider.GetRequiredService<ITradeLabelRepository>();
            var label = await labels.GetForUpdateAsync(tag.Id, a.Id, default);
            await labels.RemoveAsync(label!, default);
            await labels.SaveChangesAsync(default);
        }

        await using var raw = host.RawContext();
        (await raw.TradeLabels.CountAsync()).Should().Be(0);
        (await raw.TradeLabelLinks.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_trade_loads_with_its_label_links_and_screenshot_metadata_but_never_the_bytes()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("a@example.com", roles: Roles.User);
        var b = await host.CreateUserAsync("b@example.com", roles: Roles.User);
        var portfolio = await PortfolioAsync(host, a);
        var tradeId = await PlannedAsync(host, a, portfolio);
        var bytes = RandomNumberGenerator.GetBytes(2_000_000);
        bytes[0] = 0x89;
        var tag = new TradeLabel(a.Id, LabelKind.Tag, LabelName.Create("Breakout"), T0);
        Guid screenshotId;

        // A new label and a screenshot saved in the trade's own unit of work.
        await using (var scope = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.User)))
        {
            var trades = scope.ServiceProvider.GetRequiredService<ITradeRepository>();
            var trade = await trades.GetForUpdateAsync(tradeId, a.Id, false, default);
            trades.AddLabels([tag]);
            trade!.SetLabels([tag], T0);
            var shot = trade.AddScreenshot(ScreenshotFormat.Png, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)), ScreenshotCaption.CreateOptional("Entry"), T0);
            trades.AddScreenshotContent(new TradeScreenshotContent(shot, bytes));
            screenshotId = shot.Id;
            await trades.SaveChangesAsync(default);
        }

        await using (var scope = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.User)))
        {
            var trades = scope.ServiceProvider.GetRequiredService<ITradeRepository>();
            var before = host.Logs.Entries.Count;

            var loaded = (await trades.GetForOwnerAsync(tradeId, a.Id, false, default))!;
            var listed = (await trades.ListForOwnerAsync(a.Id, new TradeListFilter(), 0, 10, default)).Items.Single();

            loaded.LabelIds.Should().Equal(tag.Id);
            listed.LabelIds.Should().Equal(tag.Id);
            var meta = loaded.Screenshots.Should().ContainSingle().Subject;
            meta.Id.Should().Be(screenshotId);
            meta.SizeBytes.Should().Be(2_000_000);
            meta.Caption.Should().Be("Entry");
            listed.Screenshots.Should().ContainSingle();

            var sql = host.Logs.Entries.Skip(before).Where(e => e.Category == DbLoggerCategory.Database.Command.Name).Select(e => e.Message).ToList();
            sql.Should().NotBeEmpty();
            sql.Should().NotContain(m => m.Contains("trade_screenshot_contents", StringComparison.Ordinal) || m.Contains(".bytes", StringComparison.Ordinal),
                "loading a trade never selects the image bytes");

            var content = await trades.GetScreenshotContentAsync(screenshotId, a.Id, default);
            content!.Bytes.Should().Equal(bytes);
            (await trades.GetScreenshotContentAsync(screenshotId, b.Id, default)).Should().BeNull("another user's id finds nothing");
        }
    }

    private static async Task AddLabelAsync(TestHost host, Guid userId, TradeLabel label)
    {
        await using var scope = host.Scope(TestHost.Principal(userId, "u@example.com", Roles.User));
        var labels = scope.ServiceProvider.GetRequiredService<ITradeLabelRepository>();
        labels.Add(label);
        await labels.SaveChangesAsync(default);
    }

    private static async Task SetLabelsAsync(TestHost host, Guid userId, Guid tradeId, params TradeLabel[] labels)
    {
        await using var scope = host.Scope(TestHost.Principal(userId, "u@example.com", Roles.User));
        var trades = scope.ServiceProvider.GetRequiredService<ITradeRepository>();
        var trade = await trades.GetForUpdateAsync(tradeId, userId, false, default);
        trade!.SetLabels(labels, T0);
        await trades.SaveChangesAsync(default);
    }
}
