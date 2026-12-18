using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using TradeJournal.Application.Journal;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Journal;
using TradeJournal.Web.Components.Pages.Trades;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>
/// Plan task 13: the tag and mistake pickers and the screenshots section on the trade page, and the pickers on the new trade
/// form (criteria 1 to 3, 6 to 8, 21 and 23 in the UI).
/// </summary>
public sealed class TradeJournalSectionsTests : WebTestContext
{
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52];

    private IRenderedComponent<MudPopoverProvider>? _popover;

    public TradeJournalSectionsTests()
        : base(Roles.User)
    {
    }

    [Fact]
    public async Task The_picker_suggests_existing_labels_and_offers_a_new_name()
    {
        var cut = Render<LabelPicker>(p => p
            .Add(x => x.Kind, LabelKind.Tag)
            .Add(x => x.Suggestions, ["Breakout", "Earnings", "Gap fill"])
            .Add(x => x.Names, ["Earnings"]));

        (await cut.Instance.SearchAsync("break", default)).Should().Equal("break", "Breakout");
        (await cut.Instance.SearchAsync("breakout ", default)).Should().Equal("Breakout");
        (await cut.Instance.SearchAsync("", default)).Should().Equal("Breakout", "Gap fill");
        (await cut.Instance.SearchAsync("earn", default)).Should().Equal("earn");
    }

    [Fact]
    public void Typing_in_the_picker_shows_the_users_existing_labels()
    {
        var trade = SeedTrade();
        Labels.Seed(UserId, LabelKind.Tag, "Breakout");
        var (provider, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=trade-tags-input]");

        page.Find("[data-testid=trade-tags-input]").Input("brea");

        var popover = _popover!;
        popover.WaitForAssertion(() => popover.FindAll("[data-testid=trade-tags-suggestion]").Select(e => e.TextContent).Should().Contain("Breakout"));
        popover.FindAll("[data-testid=trade-tags-new]").Select(e => e.TextContent).Should().Contain("Add \"brea\"");
        provider.Should().NotBeNull();
    }

    [Fact]
    public async Task Saving_new_tags_and_a_mistake_creates_the_labels_and_shows_them_on_the_trade()
    {
        var trade = SeedTrade();
        var (_, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=save-labels]");
        var pickers = page.FindComponents<LabelPicker>();

        await page.InvokeAsync(() => pickers[0].Instance.AddAsync("Breakout"));
        await page.InvokeAsync(() => pickers[0].Instance.AddAsync("Earnings"));
        await page.InvokeAsync(() => pickers[1].Instance.AddAsync("Moved stop"));
        await page.Find("[data-testid=save-labels]").ClickAsync(new());

        page.WaitForAssertion(() => Trades.Labels.Select(l => l.Name).Should().BeEquivalentTo("Breakout", "Earnings", "Moved stop"));
        Trades.Items.Single().LabelIds.Should().HaveCount(3);
        page.WaitForAssertion(() => page.FindAll("[data-testid=trade-tags-chip]").Select(e => e.TextContent.Trim()).Should().Equal("Breakout", "Earnings"));
        page.FindAll("[data-testid=trade-mistakes-chip]").Select(e => e.TextContent.Trim()).Should().Equal("Moved stop");
    }

    [Fact]
    public async Task Typing_an_existing_name_with_other_case_and_spaces_uses_the_existing_tag()
    {
        var trade = SeedTrade();
        var breakout = Labels.Seed(UserId, LabelKind.Tag, "Breakout");
        var (_, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=save-labels]");

        await page.InvokeAsync(() => page.FindComponents<LabelPicker>()[0].Instance.AddAsync("breakout "));
        page.FindAll("[data-testid=trade-tags-chip]").Select(e => e.TextContent.Trim()).Should().Equal("Breakout");
        await page.Find("[data-testid=save-labels]").ClickAsync(new());

        page.WaitForAssertion(() => Trades.Items.Single().LabelIds.Should().Equal(breakout.Id));
        Trades.Labels.Should().ContainSingle();
    }

    [Fact]
    public async Task A_name_that_is_too_long_is_refused_with_a_message_and_nothing_is_saved()
    {
        var trade = SeedTrade();
        var (_, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=save-labels]");

        await page.InvokeAsync(() => page.FindComponents<LabelPicker>()[0].Instance.AddAsync(new string('x', 41)));
        await page.Find("[data-testid=save-labels]").ClickAsync(new());

        page.WaitForAssertion(() => page.Find("[data-testid=labels-error]").TextContent.Should().Contain(LabelName.TooLongMessage));
        Trades.Labels.Should().BeEmpty();
        Trades.Items.Single().LabelIds.Should().BeEmpty();
    }

    [Fact]
    public async Task A_change_made_in_another_tab_refuses_the_save_and_reloads_the_trade()
    {
        var trade = SeedTrade();
        var snackbar = Render<MudSnackbarProvider>();
        var (_, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=save-labels]");
        await Trades.SaveChangesAsync(default);

        await page.InvokeAsync(() => page.FindComponents<LabelPicker>()[0].Instance.AddAsync("Breakout"));
        await page.Find("[data-testid=save-labels]").ClickAsync(new());

        snackbar.WaitForAssertion(() => snackbar.Markup.Should().Contain("changed somewhere else"));
        Trades.Labels.Should().BeEmpty();
        page.FindAll("[data-testid=trade-tags-chip]").Should().BeEmpty();
    }

    [Fact]
    public async Task The_new_trade_form_saves_its_tags_and_mistakes()
    {
        Portfolios.Seed(UserId);
        Labels.Seed(UserId, LabelKind.Tag, "Breakout");
        Render<MudPopoverProvider>();
        var cut = Render<TradeNew>();
        cut.WaitForElement("[data-testid=trade-symbol-input]");
        cut.Find("[data-testid=trade-symbol-input]").Change("AAPL");
        cut.Find("[data-testid=trade-planned-entry]").Change("100");
        var pickers = cut.FindComponents<LabelPicker>();
        await cut.InvokeAsync(() => pickers[0].Instance.AddAsync("BREAKOUT"));
        await cut.InvokeAsync(() => pickers[1].Instance.AddAsync("Chased entry"));

        await cut.Find("[data-testid=save-trade]").ClickAsync(new());

        cut.WaitForAssertion(() => Trades.Items.Should().ContainSingle());
        Trades.Labels.Select(l => (l.Kind, l.Name)).Should().BeEquivalentTo([(LabelKind.Tag, "Breakout"), (LabelKind.Mistake, "Chased entry")]);
        Trades.Items.Single().LabelIds.Should().HaveCount(2);
    }

    [Fact]
    public void Uploading_a_png_with_a_caption_stores_it_and_shows_it()
    {
        var trade = SeedTrade();
        var (_, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=screenshot-caption-input]");
        var bytes = Png(2 * 1024 * 1024);

        page.Find("[data-testid=screenshot-caption-input]").Change("Daily chart");
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(bytes, "chart.png", contentType: "image/png"));

        page.WaitForAssertion(() => page.FindAll("[data-testid=screenshot-card]").Should().ContainSingle());
        var shot = Trades.Items.Single().Screenshots.Single();
        shot.Caption.Should().Be("Daily chart");
        shot.Format.Should().Be(ScreenshotFormat.Png);
        Trades.Contents.Single().Bytes.Should().Equal(bytes);
        page.Find("[data-testid=screenshot-caption]").TextContent.Should().Be("Daily chart");
        page.Find("[data-testid=screenshot-image]").GetAttribute("src").Should().Be(ScreenshotDto.UrlFor(trade.Id, shot.Id));
    }

    [Theory]
    [InlineData("gif")]
    [InlineData("svg")]
    [InlineData("big")]
    public void A_file_that_is_not_a_png_jpeg_or_webp_or_is_too_big_is_refused_and_nothing_is_stored(string kind)
    {
        var trade = SeedTrade();
        var snackbar = Render<MudSnackbarProvider>();
        var (_, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=screenshot-upload]");
        var (bytes, message) = kind switch
        {
            "gif" => ("GIF89a......"u8.ToArray(), JournalMessages.WrongFormat),
            "svg" => ("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray(), JournalMessages.WrongFormat),
            _ => ([0xFF, 0xD8, 0xFF, .. new byte[(6 * 1024 * 1024) - 3]], JournalMessages.TooBig),
        };

        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(bytes, "chart.png", contentType: "image/png"));

        snackbar.WaitForAssertion(() => snackbar.Markup.Should().Contain(message));
        Trades.Items.Single().Screenshots.Should().BeEmpty();
        Trades.Contents.Should().BeEmpty();
    }

    [Fact]
    public async Task A_caption_can_be_edited_a_screenshot_moved_up_and_one_deleted()
    {
        var trade = SeedTrade();
        var first = AddShot(trade, "First");
        var second = AddShot(trade, "Second");
        var (provider, page) = RenderDetail(trade.Id);
        page.WaitForAssertion(() => page.FindAll("[data-testid=screenshot-card]").Should().HaveCount(2));

        await page.FindAll("[data-testid=screenshot-edit]")[0].ClickAsync(new());
        page.Find("[data-testid=screenshot-caption-edit]").Change("Entry");
        await page.Find("[data-testid=screenshot-caption-save]").ClickAsync(new());
        page.WaitForAssertion(() => page.FindAll("[data-testid=screenshot-caption]").Select(e => e.TextContent).Should().Equal("Entry", "Second"));

        await page.FindAll("[data-testid=screenshot-up]")[1].ClickAsync(new());
        page.WaitForAssertion(() => page.FindAll("[data-testid=screenshot-caption]").Select(e => e.TextContent).Should().Equal("Second", "Entry"));

        _ = page.FindAll("[data-testid=screenshot-delete]")[0].ClickAsync(new());
        provider.WaitForAssertion(() => provider.Markup.Should().Contain("Delete this screenshot?"));
        await provider.FindAll("button").First(b => b.TextContent.Trim() == "Delete").ClickAsync(new());

        page.WaitForAssertion(() => page.FindAll("[data-testid=screenshot-caption]").Select(e => e.TextContent).Should().Equal("Entry"));
        Trades.Items.Single().Screenshots.Select(s => s.Id).Should().Equal(first.Id);
        Trades.Contents.Select(c => c.ScreenshotId).Should().Equal(first.Id);
        second.Should().NotBeNull();
    }

    [Fact]
    public async Task With_amounts_hidden_no_image_is_requested_until_show_is_pressed_on_that_one()
    {
        var trade = SeedTrade();
        var first = AddShot(trade, "First");
        var second = AddShot(trade, "Second");
        Preferences.Hide[UserId] = true;
        var (_, page) = RenderDetail(trade.Id);
        page.WaitForAssertion(() => page.FindAll("[data-testid=screenshot-placeholder]").Should().HaveCount(2));
        page.FindAll("img").Should().BeEmpty();
        page.Markup.Should().NotContain("/screenshots/");
        page.Find("[data-testid=screenshot-placeholder]").TextContent.Should().Contain("May show dollar amounts");

        await page.FindAll("[data-testid=screenshot-show]")[1].ClickAsync(new());

        page.FindAll("img").Select(i => i.GetAttribute("src")).Should().Equal(ScreenshotDto.UrlFor(trade.Id, second.Id));
        page.FindAll("[data-testid=screenshot-placeholder]").Should().ContainSingle();
        page.Markup.Should().NotContain(first.Id.ToString());
    }

    [Fact]
    public void With_amounts_shown_images_load_with_the_page()
    {
        var trade = SeedTrade();
        var shot = AddShot(trade, null);

        var (_, page) = RenderDetail(trade.Id);

        page.WaitForAssertion(() => page.Find("[data-testid=screenshot-image]").GetAttribute("src").Should().Be(ScreenshotDto.UrlFor(trade.Id, shot.Id)));
        page.FindAll("[data-testid=screenshot-placeholder]").Should().BeEmpty();
    }

    private (IRenderedComponent<MudDialogProvider> Provider, IRenderedComponent<TradeDetail> Page) RenderDetail(Guid id)
    {
        _popover = Render<MudPopoverProvider>();
        var provider = Render<MudDialogProvider>();
        var page = Render<TradeDetail>(p => p.Add(x => x.Id, id));
        return (provider, page);
    }

    private Trade SeedTrade()
    {
        var portfolio = Portfolios.Seed(UserId);
        return Trades.Seed(JournalTrades.Closed(UserId, portfolio.Id, "AAPL", 110m));
    }

    private TradeScreenshot AddShot(Trade trade, string? caption)
    {
        var bytes = Png(64);
        var shot = trade.AddScreenshot(ScreenshotFormat.Png, bytes.Length, new string('a', 64), ScreenshotCaption.CreateOptional(caption), trade.UpdatedAtUtc);
        Trades.Contents.Add(new TradeScreenshotContent(shot, bytes));
        return shot;
    }

    private static byte[] Png(int size)
    {
        var bytes = new byte[size];
        PngHeader.CopyTo(bytes, 0);
        for (var i = PngHeader.Length; i < size; i++)
        {
            bytes[i] = (byte)(i % 251);
        }

        return bytes;
    }
}
