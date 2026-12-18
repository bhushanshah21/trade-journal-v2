using System.Net;
using System.Security.Cryptography;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>Journal plan task 11: the screenshot endpoint's ownership, status codes and headers (criteria 9, 10).</summary>
public sealed class ScreenshotEndpointTests : IClassFixture<EndpointFactory>
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    private readonly EndpointFactory _factory;
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Trade _trade;
    private readonly TradeScreenshot _png;
    private readonly TradeScreenshot _jpeg;
    private readonly byte[] _pngBytes = Image(5_000, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

    public ScreenshotEndpointTests(EndpointFactory factory)
    {
        _factory = factory;
        _trade = new Trade(_owner, Guid.NewGuid(), Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(100m), null, null, null, T0);
        _png = Add(factory, _trade, ScreenshotFormat.Png, _pngBytes);
        _jpeg = Add(factory, _trade, ScreenshotFormat.Jpeg, Image(100, [0xFF, 0xD8, 0xFF, 0xE0]));
        factory.Trades.Seed(_trade);
    }

    private string UrlFor(TradeScreenshot shot, Guid? tradeId = null) => $"/trades/{tradeId ?? _trade.Id}/screenshots/{shot.Id}";

    [Fact]
    public async Task The_owner_gets_the_image_with_its_type_a_fixed_name_and_no_caching_or_sniffing()
    {
        using var client = _factory.ClientFor(_owner);

        using var response = await client.GetAsync(UrlFor(_png));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsByteArrayAsync()).Should().Equal(_pngBytes);
        response.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        response.Headers.CacheControl!.Private.Should().BeTrue();
        response.Headers.CacheControl.NoStore.Should().BeTrue();
        var disposition = response.Content.Headers.ContentDisposition!;
        disposition.DispositionType.Should().Be("inline");
        disposition.FileName.Should().Be("screenshot.png");

        using var jpeg = await client.GetAsync(UrlFor(_jpeg));
        jpeg.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
        jpeg.Content.Headers.ContentDisposition!.FileName.Should().Be("screenshot.jpg");
    }

    [Fact]
    public async Task Another_user_gets_404_for_the_owners_screenshot()
    {
        using var client = _factory.ClientFor(Guid.NewGuid());

        using var response = await client.GetAsync(UrlFor(_png));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsByteArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_missing_screenshot_or_a_wrong_trade_id_is_404()
    {
        using var client = _factory.ClientFor(_owner);

        using var missing = await client.GetAsync($"/trades/{_trade.Id}/screenshots/{Guid.NewGuid()}");
        using var wrongTrade = await client.GetAsync(UrlFor(_png, Guid.NewGuid()));

        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        wrongTrade.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_anonymous_request_gets_401_not_a_login_redirect()
    {
        using var client = _factory.ClientFor(null);

        using var response = await client.GetAsync(UrlFor(_png));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.Location.Should().BeNull();
    }

    [Fact]
    public async Task Other_pages_still_redirect_anonymous_users_to_login()
    {
        using var client = _factory.ClientFor(null);

        using var response = await client.GetAsync("/trades");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.ToString().Should().Contain("/account/login");
    }

    private static TradeScreenshot Add(EndpointFactory factory, Trade trade, ScreenshotFormat format, byte[] bytes)
    {
        var shot = trade.AddScreenshot(format, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)), null, T0);
        factory.Trades.Contents.Add(new TradeScreenshotContent(shot, bytes));
        return shot;
    }

    private static byte[] Image(int size, byte[] header)
    {
        var bytes = RandomNumberGenerator.GetBytes(size);
        header.CopyTo(bytes, 0);
        return bytes;
    }
}
