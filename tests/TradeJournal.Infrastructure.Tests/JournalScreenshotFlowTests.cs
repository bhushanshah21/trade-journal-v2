using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Tests.Support;
using static TradeJournal.Infrastructure.Tests.Support.JournalSeed;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Journal plan task 8 against PostgreSQL: screenshots added, read back, reordered and deleted (criteria 6, 8, 9).</summary>
[Collection(PostgresCollection.Name)]
public sealed class JournalScreenshotFlowTests(PostgresFixture fixture)
{
    [Fact]
    public async Task A_screenshot_is_stored_read_back_by_its_owner_only_and_its_bytes_go_when_deleted()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("a@example.com", roles: Roles.User);
        var b = await host.CreateUserAsync("b@example.com", roles: Roles.User);
        var tradeId = await PlannedAsync(host, a, await PortfolioAsync(host, a));
        var png = Png(2 * 1024 * 1024);
        var jpeg = Png(1000);
        jpeg[0] = 0xFF;
        jpeg[1] = 0xD8;
        jpeg[2] = 0xFF;

        var first = await SendAsync(host, a, new AddScreenshotCommand(tradeId, new MemoryStream(png), png.Length, "Entry", await VersionAsync(host, a, tradeId)));
        var second = await SendAsync(host, a, new AddScreenshotCommand(tradeId, new MemoryStream(jpeg), jpeg.Length, null, await VersionAsync(host, a, tradeId)));
        await SendAsync(host, a, new MoveScreenshotCommand(tradeId, second, 0, await VersionAsync(host, a, tradeId)));

        var file = await SendAsync(host, a, new GetMyScreenshotQuery(tradeId, first));
        file.Bytes.Should().Equal(png);
        file.ContentType.Should().Be("image/png");
        await FluentActions.Awaiting(() => SendAsync(host, b, new GetMyScreenshotQuery(tradeId, first))).Should().ThrowAsync<NotFoundException>();
        (await SendAsync(host, a, new Application.Trades.GetMyTradeQuery(tradeId))).Screenshots.Select(s => s.Id).Should().Equal(second, first);

        await SendAsync(host, a, new DeleteScreenshotCommand(tradeId, first, await VersionAsync(host, a, tradeId)));

        await using var raw = host.RawContext();
        (await raw.TradeScreenshots.Select(s => new { s.Id, s.Sequence }).ToListAsync()).Should().ContainSingle().Which.Should().BeEquivalentTo(new { Id = second, Sequence = 0 });
        (await raw.TradeScreenshotContents.Select(c => c.ScreenshotId).ToListAsync()).Should().Equal(second);
    }

    private static byte[] Png(int size)
    {
        var bytes = RandomNumberGenerator.GetBytes(size);
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        return bytes;
    }
}
