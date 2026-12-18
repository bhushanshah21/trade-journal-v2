using System.Text;
using TradeJournal.Domain.Common;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>Journal plan task 2: format detection, captions and the trade's screenshot methods (criteria 6, 7, 8).</summary>
public sealed class ScreenshotTests
{
    private static readonly string Hash = new('a', 64);

    public static TheoryData<byte[], ScreenshotFormat> RealHeaders
    {
        get
        {
            var data = new TheoryData<byte[], ScreenshotFormat>();
            data.Add(Bytes(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52), ScreenshotFormat.Png);
            data.Add(Bytes(0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01), ScreenshotFormat.Jpeg);
            data.Add(Bytes(0xFF, 0xD8, 0xFF, 0xE1, 0x2E, 0x8A, 0x45, 0x78, 0x69, 0x66, 0x00, 0x00), ScreenshotFormat.Jpeg);
            data.Add([.. "RIFF"u8, 0x24, 0x10, 0x00, 0x00, .. "WEBPVP8 "u8], ScreenshotFormat.WebP);
            return data;
        }
    }

    public static TheoryData<byte[]> NotScreenshots
    {
        get
        {
            var data = new TheoryData<byte[]>();
            data.Add("GIF89a\u0001\u0000\u0001\u0000"u8.ToArray());
            data.Add("GIF87a"u8.ToArray());
            data.Add(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"));
            data.Add(Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><svg/>"));
            data.Add(Encoding.UTF8.GetBytes("Just some text pretending to be chart.png"));
            data.Add([]);
            data.Add(Bytes(0x89, 0x50, 0x4E));
            data.Add(Bytes(0xFF, 0xD8));
            data.Add([.. "RIFF"u8, 0x24, 0x10, 0x00, 0x00, .. "WAVE"u8]);
            data.Add("RIFF\u0000\u0000"u8.ToArray());
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(RealHeaders))]
    public void Real_png_jpeg_and_webp_headers_are_detected(byte[] header, ScreenshotFormat format) =>
        ScreenshotFormatDetector.Detect(header).Should().Be(format);

    [Theory]
    [MemberData(nameof(NotScreenshots))]
    public void Gif_svg_text_and_empty_input_are_not_screenshots(byte[] header) =>
        ScreenshotFormatDetector.Detect(header).Should().BeNull();

    [Theory]
    [InlineData(ScreenshotFormat.Png, "image/png", "png")]
    [InlineData(ScreenshotFormat.Jpeg, "image/jpeg", "jpg")]
    [InlineData(ScreenshotFormat.WebP, "image/webp", "webp")]
    public void Each_format_has_a_content_type_and_extension(ScreenshotFormat format, string contentType, string extension)
    {
        ScreenshotFormatDetector.ContentType(format).Should().Be(contentType);
        ScreenshotFormatDetector.Extension(format).Should().Be(extension);
    }

    [Fact]
    public void A_caption_is_trimmed_optional_and_at_most_200_characters()
    {
        ScreenshotCaption.CreateOptional(null).Should().BeNull();
        ScreenshotCaption.CreateOptional("   ").Should().BeNull();
        ScreenshotCaption.CreateOptional("  Entry on the 5m chart ")!.Value.Should().Be("Entry on the 5m chart");
        ScreenshotCaption.Check(new string('x', 200)).Should().BeNull();
        ScreenshotCaption.Check(new string('x', 201)).Should().Be(ScreenshotCaption.TooLongMessage);
        FluentActions.Invoking(() => ScreenshotCaption.CreateOptional(new string('x', 201))).Should().Throw<DomainException>();
    }

    [Fact]
    public void Adding_a_screenshot_records_its_metadata_at_the_end_of_the_order()
    {
        var trade = Long();

        var first = trade.AddScreenshot(ScreenshotFormat.Png, 2_000_000, Hash, ScreenshotCaption.CreateOptional("Entry"), Now);
        var second = trade.AddScreenshot(ScreenshotFormat.Jpeg, 1, Hash, null, Now);

        trade.Screenshots.Should().Equal(first, second);
        first.TradeId.Should().Be(trade.Id);
        first.OwnerUserId.Should().Be(Owner);
        first.Format.Should().Be(ScreenshotFormat.Png);
        first.SizeBytes.Should().Be(2_000_000);
        first.Sha256.Should().Be(Hash);
        first.Caption.Should().Be("Entry");
        first.UploadedAtUtc.Should().Be(Now);
        first.Sequence.Should().Be(0);
        second.Sequence.Should().Be(1);
        second.Caption.Should().BeNull();
        trade.UpdatedAtUtc.Should().Be(Now);
    }

    [Theory]
    [InlineData(0L, TradeScreenshot.EmptyMessage)]
    [InlineData(5L * 1024 * 1024 + 1, TradeScreenshot.TooBigMessage)]
    [InlineData(6L * 1024 * 1024, TradeScreenshot.TooBigMessage)]
    public void A_screenshot_is_1_byte_to_5_MB(long size, string message)
    {
        var trade = Long();

        FluentActions.Invoking(() => trade.AddScreenshot(ScreenshotFormat.Jpeg, size, Hash, null, Now))
            .Should().Throw<DomainException>().WithMessage(message);
        trade.AddScreenshot(ScreenshotFormat.Jpeg, TradeScreenshot.MaxSizeBytes, Hash, null, Now).SizeBytes.Should().Be(5_242_880);
        trade.Screenshots.Should().ContainSingle();
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("gggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggg")]
    public void A_screenshot_needs_a_lower_case_hex_sha256(string hash) =>
        FluentActions.Invoking(() => Long().AddScreenshot(ScreenshotFormat.Png, 10, hash, null, Now)).Should().Throw<DomainException>();

    [Fact]
    public void A_trade_can_have_up_to_10_screenshots()
    {
        var trade = Long();
        for (var i = 0; i < 10; i++)
        {
            trade.AddScreenshot(ScreenshotFormat.Png, 10, Hash, null, Now);
        }

        FluentActions.Invoking(() => trade.AddScreenshot(ScreenshotFormat.Png, 10, Hash, null, Now))
            .Should().Throw<DomainException>().WithMessage(TradeScreenshot.TooManyMessage);
        trade.Screenshots.Select(s => s.Sequence).Should().Equal(Enumerable.Range(0, 10));
    }

    [Fact]
    public void An_unknown_format_is_refused() =>
        FluentActions.Invoking(() => Long().AddScreenshot((ScreenshotFormat)7, 10, Hash, null, Now))
            .Should().Throw<DomainException>().WithMessage(TradeScreenshot.WrongFormatMessage);

    [Fact]
    public void A_caption_can_be_edited_and_cleared()
    {
        var trade = Long();
        var shot = trade.AddScreenshot(ScreenshotFormat.Png, 10, Hash, null, T0);

        trade.EditScreenshotCaption(shot.Id, null, Now).Should().BeFalse();
        trade.UpdatedAtUtc.Should().Be(T0);
        trade.EditScreenshotCaption(shot.Id, ScreenshotCaption.CreateOptional("Exit"), Now).Should().BeTrue();
        shot.Caption.Should().Be("Exit");
        trade.UpdatedAtUtc.Should().Be(Now);
        trade.EditScreenshotCaption(shot.Id, ScreenshotCaption.CreateOptional(" "), Now).Should().BeTrue();
        shot.Caption.Should().BeNull();
    }

    [Fact]
    public void Moving_a_screenshot_renumbers_the_order()
    {
        var trade = Long();
        var a = trade.AddScreenshot(ScreenshotFormat.Png, 10, Hash, null, T0);
        var b = trade.AddScreenshot(ScreenshotFormat.Png, 10, Hash, null, T0);
        var c = trade.AddScreenshot(ScreenshotFormat.Png, 10, Hash, null, T0);

        trade.MoveScreenshot(c.Id, 0, Now).Should().BeTrue();
        trade.Screenshots.Should().Equal(c, a, b);
        trade.Screenshots.Select(s => s.Sequence).Should().Equal(0, 1, 2);

        trade.MoveScreenshot(a.Id, 1, Now).Should().BeFalse("it is already second");
        trade.MoveScreenshot(c.Id, 2, Now).Should().BeTrue();
        trade.Screenshots.Should().Equal(a, b, c);

        FluentActions.Invoking(() => trade.MoveScreenshot(a.Id, 3, Now)).Should().Throw<DomainException>();
        FluentActions.Invoking(() => trade.MoveScreenshot(a.Id, -1, Now)).Should().Throw<DomainException>();
    }

    [Fact]
    public void Removing_a_screenshot_closes_the_gap_in_the_order()
    {
        var trade = Long();
        var a = trade.AddScreenshot(ScreenshotFormat.Png, 10, Hash, null, T0);
        var b = trade.AddScreenshot(ScreenshotFormat.Png, 10, Hash, null, T0);
        var c = trade.AddScreenshot(ScreenshotFormat.Png, 10, Hash, null, T0);

        trade.RemoveScreenshot(a.Id, Now);

        trade.Screenshots.Should().Equal(b, c);
        trade.Screenshots.Select(s => s.Sequence).Should().Equal(0, 1);
        trade.HasScreenshot(a.Id).Should().BeFalse();
        trade.UpdatedAtUtc.Should().Be(Now);
        FluentActions.Invoking(() => trade.RemoveScreenshot(a.Id, Now)).Should().Throw<DomainException>().WithMessage(TradeScreenshot.NotFoundMessage);
    }

    [Fact]
    public void A_deleted_trades_screenshots_cant_change()
    {
        var trade = Long();
        var shot = trade.AddScreenshot(ScreenshotFormat.Png, 10, Hash, null, T0);
        trade.Delete(Owner, T0);

        FluentActions.Invoking(() => trade.AddScreenshot(ScreenshotFormat.Png, 10, Hash, null, Now)).Should().Throw<DomainException>();
        FluentActions.Invoking(() => trade.EditScreenshotCaption(shot.Id, null, Now)).Should().Throw<DomainException>();
        FluentActions.Invoking(() => trade.MoveScreenshot(shot.Id, 0, Now)).Should().Throw<DomainException>();
        FluentActions.Invoking(() => trade.RemoveScreenshot(shot.Id, Now)).Should().Throw<DomainException>();
    }

    [Fact]
    public void The_content_belongs_to_its_screenshot_and_matches_its_size()
    {
        var trade = Long();
        var shot = trade.AddScreenshot(ScreenshotFormat.Png, 3, Hash, null, T0);

        var content = new TradeScreenshotContent(shot, [1, 2, 3]);

        content.ScreenshotId.Should().Be(shot.Id);
        content.OwnerUserId.Should().Be(Owner);
        content.Bytes.Should().Equal(1, 2, 3);
        FluentActions.Invoking(() => new TradeScreenshotContent(shot, [1, 2])).Should().Throw<DomainException>();
    }

    private static byte[] Bytes(params byte[] bytes) => bytes;
}
