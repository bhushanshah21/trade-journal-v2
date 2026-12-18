using System.Security.Cryptography;
using System.Text;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests;

/// <summary>Journal plan task 8: screenshot commands and <see cref="GetMyScreenshotQuery"/> (criteria 6 to 10, 21, 23).</summary>
public sealed class ScreenshotCommandTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    private readonly Guid _me = Guid.NewGuid();

    private async Task<(AppHarness App, Guid TradeId)> SetupAsync(bool hide = false)
    {
        var app = new AppHarness(FakeCurrentUser.User(_me));
        app.Preferences.Hide[_me] = hide;
        var portfolioId = app.Portfolios.Seed(_me, "Main", 25_000m, "USD").Id;
        var id = await app.Dispatcher.Send(new CreateTradeCommand(portfolioId, "AAPL", TradeDirection.Long, null, 100m, 95m, [], null, null, null, null));
        return (app, id);
    }

    private static uint Version(AppHarness app, Guid id) => app.Trades.Items.Single(t => t.Id == id).Version;

    private static Trade TradeOf(AppHarness app, Guid id) => app.Trades.Items.Single(t => t.Id == id);

    internal static byte[] Png(int size) => Image(size, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

    internal static byte[] Jpeg(int size) => Image(size, [0xFF, 0xD8, 0xFF, 0xE0]);

    internal static byte[] WebP(int size) => Image(size, [.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8]);

    private static byte[] Image(int size, byte[] header)
    {
        var bytes = RandomNumberGenerator.GetBytes(size);
        header.CopyTo(bytes, 0);
        return bytes;
    }

    private static Task<Guid> AddAsync(AppHarness app, Guid tradeId, byte[] bytes, string? caption = null) =>
        app.Dispatcher.Send(new AddScreenshotCommand(tradeId, new MemoryStream(bytes), bytes.Length, caption, Version(app, tradeId)));

    [Fact]
    public async Task A_png_with_a_caption_is_stored_byte_for_byte_and_listed_on_the_trade()
    {
        var (app, tradeId) = await SetupAsync();
        var bytes = Png(2 * 1024 * 1024);
        var saves = app.Trades.Saves;

        var id = await AddAsync(app, tradeId, bytes, " Entry on the 5 minute chart ");

        app.Trades.Saves.Should().Be(saves + 1);
        var stored = TradeOf(app, tradeId).Screenshots.Should().ContainSingle().Subject;
        stored.Should().BeEquivalentTo(new
        {
            Id = id,
            Format = ScreenshotFormat.Png,
            SizeBytes = bytes.Length,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
            Caption = "Entry on the 5 minute chart",
            Sequence = 0,
        });
        app.Trades.Contents.Should().ContainSingle().Which.Bytes.Should().Equal(bytes);

        var dto = await app.Dispatcher.Send(new GetMyTradeQuery(tradeId));
        dto.Screenshots.Should().ContainSingle().Which.Should().Be(
            new ScreenshotDto(id, ScreenshotFormat.Png, "Entry on the 5 minute chart", app.Clock.UtcNow, $"/trades/{tradeId}/screenshots/{id}"));
        dto.ScreenshotsDeferred.Should().BeFalse();

        var file = await app.Dispatcher.Send(new GetMyScreenshotQuery(tradeId, id));
        file.Bytes.Should().Equal(bytes);
        file.ContentType.Should().Be("image/png");
        file.FileName.Should().Be("screenshot.png");
    }

    [Fact]
    public async Task Jpeg_and_webp_are_detected_from_their_bytes()
    {
        var (app, tradeId) = await SetupAsync();
        var jpeg = await AddAsync(app, tradeId, Jpeg(1000));
        var webp = await AddAsync(app, tradeId, WebP(1000));

        (await app.Dispatcher.Send(new GetMyScreenshotQuery(tradeId, jpeg))).Should().Match<ScreenshotFile>(f => f.ContentType == "image/jpeg" && f.FileName == "screenshot.jpg");
        (await app.Dispatcher.Send(new GetMyScreenshotQuery(tradeId, webp))).Should().Match<ScreenshotFile>(f => f.ContentType == "image/webp" && f.FileName == "screenshot.webp");
    }

    public static TheoryData<byte[], string> BadFiles()
    {
        var data = new TheoryData<byte[], string>();
        data.Add([.. "GIF89a"u8, 1, 2, 3, 4, 5, 6], JournalMessages.WrongFormat);
        data.Add(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script/></svg>"), JournalMessages.WrongFormat);
        data.Add(Encoding.UTF8.GetBytes("just some text named chart.png"), JournalMessages.WrongFormat);
        data.Add([0x89, 0x50], JournalMessages.WrongFormat);
        data.Add([], TradeScreenshot.EmptyMessage);
        return data;
    }

    [Theory]
    [MemberData(nameof(BadFiles))]
    public async Task Files_that_arent_png_jpeg_or_webp_are_refused_and_nothing_is_stored(byte[] bytes, string message)
    {
        var (app, tradeId) = await SetupAsync();
        var saves = app.Trades.Saves;

        await FluentActions.Awaiting(() => AddAsync(app, tradeId, bytes)).Should().ThrowAsync<BusinessRuleException>().WithMessage(message);

        app.Trades.Saves.Should().Be(saves);
        TradeOf(app, tradeId).Screenshots.Should().BeEmpty();
        app.Trades.Contents.Should().BeEmpty();
    }

    [Fact]
    public async Task A_file_over_5_mb_is_refused_without_reading_past_5_mb_plus_1_byte()
    {
        var (app, tradeId) = await SetupAsync();
        var big = Jpeg(6 * 1024 * 1024);

        // Its declared length alone refuses it.
        var unread = new CountingStream(big);
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddScreenshotCommand(tradeId, unread, big.Length, null, Version(app, tradeId))))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("A screenshot can't be bigger than 5 MB.");
        unread.BytesRead.Should().Be(0);

        // A wrong declared length still stops at 5 MB + 1 byte.
        var lying = new CountingStream(big);
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddScreenshotCommand(tradeId, lying, 1000, null, Version(app, tradeId))))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(JournalMessages.TooBig);
        lying.BytesRead.Should().Be(TradeScreenshot.MaxSizeBytes + 1);

        // Exactly 5 MB is fine.
        await AddAsync(app, tradeId, Jpeg(TradeScreenshot.MaxSizeBytes));
        app.Trades.Contents.Should().ContainSingle();
    }

    [Fact]
    public async Task An_eleventh_screenshot_is_refused_before_its_bytes_are_read()
    {
        var (app, tradeId) = await SetupAsync();
        for (var i = 0; i < 10; i++)
        {
            await AddAsync(app, tradeId, Png(100));
        }

        var eleventh = new CountingStream(Png(100));
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new AddScreenshotCommand(tradeId, eleventh, 100, null, Version(app, tradeId))))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("A trade can have up to 10 screenshots.");

        eleventh.BytesRead.Should().Be(0);
        TradeOf(app, tradeId).Screenshots.Should().HaveCount(10);
        app.Trades.Contents.Should().HaveCount(10);
    }

    [Fact]
    public async Task A_caption_over_200_characters_is_refused()
    {
        var (app, tradeId) = await SetupAsync();
        var id = await AddAsync(app, tradeId, Png(100));
        var tooLong = new string('x', 201);

        var add = await FluentActions.Awaiting(() => AddAsync(app, tradeId, Png(100), tooLong)).Should().ThrowAsync<RequestValidationException>();
        add.Which.Errors["Caption"].Should().Contain(ScreenshotCaption.TooLongMessage);
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new UpdateScreenshotCaptionCommand(tradeId, id, tooLong, Version(app, tradeId))))
            .Should().ThrowAsync<RequestValidationException>();
        TradeOf(app, tradeId).Screenshots.Should().ContainSingle().Which.Caption.Should().BeNull();
    }

    [Fact]
    public async Task Captions_order_and_deletes_apply_and_a_deleted_screenshots_bytes_are_gone()
    {
        var (app, tradeId) = await SetupAsync();
        var first = await AddAsync(app, tradeId, Png(100), "First");
        var second = await AddAsync(app, tradeId, Jpeg(100));
        var third = await AddAsync(app, tradeId, WebP(100));

        await app.Dispatcher.Send(new UpdateScreenshotCaptionCommand(tradeId, second, "Exit", Version(app, tradeId)));
        await app.Dispatcher.Send(new UpdateScreenshotCaptionCommand(tradeId, first, " ", Version(app, tradeId)));
        await app.Dispatcher.Send(new MoveScreenshotCommand(tradeId, third, 0, Version(app, tradeId)));

        var dto = await app.Dispatcher.Send(new GetMyTradeQuery(tradeId));
        dto.Screenshots.Select(s => (s.Id, s.Caption)).Should().Equal((third, null), (first, null), (second, "Exit"));

        await app.Dispatcher.Send(new DeleteScreenshotCommand(tradeId, first, Version(app, tradeId)));

        TradeOf(app, tradeId).Screenshots.Select(s => (s.Id, s.Sequence)).Should().Equal((third, 0), (second, 1));
        app.Trades.Contents.Select(c => c.ScreenshotId).Should().BeEquivalentTo([third, second]);
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new GetMyScreenshotQuery(tradeId, first)))
            .Should().ThrowAsync<NotFoundException>().WithMessage(JournalMessages.ScreenshotNotFound);
    }

    [Fact]
    public async Task Unchanged_captions_and_moves_write_nothing_and_bad_positions_are_refused()
    {
        var (app, tradeId) = await SetupAsync();
        var first = await AddAsync(app, tradeId, Png(100), "Entry");
        await AddAsync(app, tradeId, Png(100));
        var saves = app.Trades.Saves;

        await app.Dispatcher.Send(new UpdateScreenshotCaptionCommand(tradeId, first, "Entry ", Version(app, tradeId)));
        await app.Dispatcher.Send(new MoveScreenshotCommand(tradeId, first, 0, Version(app, tradeId)));
        app.Trades.Saves.Should().Be(saves);

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new MoveScreenshotCommand(tradeId, first, 5, Version(app, tradeId))))
            .Should().ThrowAsync<BusinessRuleException>();
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new MoveScreenshotCommand(tradeId, first, 10, Version(app, tradeId))))
            .Should().ThrowAsync<RequestValidationException>();
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new DeleteScreenshotCommand(tradeId, Guid.NewGuid(), Version(app, tradeId))))
            .Should().ThrowAsync<NotFoundException>().WithMessage(JournalMessages.ScreenshotNotFound);
        app.Trades.Saves.Should().Be(saves);
    }

    [Fact]
    public async Task A_stale_version_is_refused_for_every_screenshot_change()
    {
        var (app, tradeId) = await SetupAsync();
        var id = await AddAsync(app, tradeId, Png(100));
        var stale = Version(app, tradeId) - 1;
        var saves = app.Trades.Saves;

        var attempts = new Func<Task>[]
        {
            () => app.Dispatcher.Send(new AddScreenshotCommand(tradeId, new MemoryStream(Png(100)), 100, null, stale)),
            () => app.Dispatcher.Send(new UpdateScreenshotCaptionCommand(tradeId, id, "x", stale)),
            () => app.Dispatcher.Send(new MoveScreenshotCommand(tradeId, id, 0, stale)),
            () => app.Dispatcher.Send(new DeleteScreenshotCommand(tradeId, id, stale)),
        };
        foreach (var attempt in attempts)
        {
            await attempt.Should().ThrowAsync<ConcurrencyException>();
        }

        app.Trades.Saves.Should().Be(saves);
        app.Trades.Contents.Should().ContainSingle();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Screenshots_are_deferred_while_amounts_are_hidden(bool hide)
    {
        var (app, tradeId) = await SetupAsync(hide);
        var id = await AddAsync(app, tradeId, Png(100), "Broker window");

        var detail = await app.Dispatcher.Send(new GetMyTradeQuery(tradeId));
        var row = (await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter()))).Items.Single();

        detail.ScreenshotsDeferred.Should().Be(hide);
        row.ScreenshotsDeferred.Should().Be(hide);
        detail.Screenshots.Should().ContainSingle().Which.Id.Should().Be(id);
        row.Screenshots.Should().ContainSingle();

        // Show loads that one image on request either way.
        (await app.Dispatcher.Send(new GetMyScreenshotQuery(tradeId, id))).Bytes.Should().HaveCount(100);
    }

    [Fact]
    public async Task A_deleted_trades_screenshot_is_not_found()
    {
        var (app, tradeId) = await SetupAsync();
        var id = await AddAsync(app, tradeId, Png(100));
        await app.Dispatcher.Send(new DeleteTradeCommand(tradeId, Version(app, tradeId)));

        await FluentActions.Awaiting(() => app.Dispatcher.Send(new GetMyScreenshotQuery(tradeId, id))).Should().ThrowAsync<NotFoundException>();
        await FluentActions.Awaiting(() => app.Dispatcher.Send(new GetMyScreenshotQuery(Guid.NewGuid(), id))).Should().ThrowAsync<NotFoundException>();
    }

    public static TheoryData<string> Callers => new() { "user", "admin" };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Another_user_cant_read_or_change_a_users_screenshots(string caller)
    {
        var ownerId = Guid.NewGuid();
        var intruder = caller == "admin" ? FakeCurrentUser.Admin() : FakeCurrentUser.User();
        var app = new AppHarness(intruder);
        var portfolio = app.Portfolios.Seed(ownerId);
        var trade = new Trade(ownerId, portfolio.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(100m), null, null, null, T0);
        var bytes = Png(100);
        var shot = trade.AddScreenshot(ScreenshotFormat.Png, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)), ScreenshotCaption.CreateOptional("Mine"), T0);
        app.Trades.Seed(trade);
        app.Trades.Contents.Add(new TradeScreenshotContent(shot, bytes));
        var v = trade.Version;

        var attempts = new Func<Task>[]
        {
            () => app.Dispatcher.Send(new GetMyScreenshotQuery(trade.Id, shot.Id)),
            () => app.Dispatcher.Send(new AddScreenshotCommand(trade.Id, new MemoryStream(Png(100)), 100, null, v)),
            () => app.Dispatcher.Send(new UpdateScreenshotCaptionCommand(trade.Id, shot.Id, "Hacked", v)),
            () => app.Dispatcher.Send(new MoveScreenshotCommand(trade.Id, shot.Id, 0, v)),
            () => app.Dispatcher.Send(new DeleteScreenshotCommand(trade.Id, shot.Id, v)),
        };
        foreach (var attempt in attempts)
        {
            await attempt.Should().ThrowAsync<NotFoundException>();
        }

        app.Trades.Saves.Should().Be(0);
        trade.Screenshots.Should().ContainSingle().Which.Caption.Should().Be("Mine");
        app.Trades.Contents.Should().ContainSingle();
    }

    /// <summary>A stream that counts what was read from it (MemoryStream's async reads go through these).</summary>
    private sealed class CountingStream(byte[] bytes) : MemoryStream(bytes)
    {
        public long BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            var read = base.Read(buffer);
            BytesRead += read;
            return read;
        }
    }
}
