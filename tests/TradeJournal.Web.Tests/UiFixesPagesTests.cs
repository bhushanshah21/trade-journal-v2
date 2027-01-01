using MudBlazor;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components;
using TradeJournal.Web.Components.Pages;
using TradeJournal.Web.Components.Pages.Journal;
using TradeJournal.Web.Components.Pages.Trades;
using TradeJournal.Web.Components.Shared;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>UI fixes plan (docs/plans/ui-fixes.md): formats (5 to 8), the trade page (13, 14), targets (15), confirmations (16), the new trade form (18) and home (19).</summary>
public sealed class UiFixesPagesTests : WebTestContext
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    public UiFixesPagesTests()
        : base(Roles.User)
    {
    }

    [Theory]
    [InlineData("447.066666", "447.07")]
    [InlineData("0.0525", "0.0525")]
    [InlineData("0.5", "0.50")]
    [InlineData("1234.5", "1,234.50")]
    public void Criterion_5_worked_out_averages_show_two_places_or_four_below_one(string value, string shown) =>
        TradeFormat.Average(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(shown);

    [Theory]
    [InlineData("190.2", "190.20")]
    [InlineData("1.2345", "1.2345")]
    public void Criterion_5_typed_prices_show_as_typed(string value, string shown) =>
        TradeFormat.Price(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(shown);

    [Theory]
    [InlineData("0", "0.00R")]
    [InlineData("2.0222", "2.02R")]
    [InlineData("-1.355", "-1.36R")]
    public void Criterion_6_r_always_shows_two_places(string value, string shown)
    {
        var r = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        TradeFormat.R(r, hasStop: true).Should().Be(shown);
        JournalFormat.R(r).Should().Be(shown);
    }

    [Fact]
    public void Criterion_7_money_in_lists_carries_its_currency_code_and_hidden_never_does()
    {
        TradeFormat.MoneyWithCode(208m, "USD", false).Should().Be("USD 208.00");
        TradeFormat.MoneyWithCode(1500m, "JPY", false).Should().Be("JPY 1,500");
        TradeFormat.MoneyWithCode(null, "USD", true).Should().Be("Hidden");
        TradeFormat.Money(208m, "USD", false).Should().Be("208.00", "the trade page names the currency in its header");
    }

    [Fact]
    public void Criterion_13_a_closed_trade_has_no_open_quantity_tile_and_its_stop_is_the_final_stop()
    {
        var trade = SeedTrade(closed: true);

        var cut = RenderDetail(trade.Id).Page;

        cut.WaitForAssertion(() => cut.Find("[data-testid=metric-active-stop]").TextContent.Should().Be("95.00"));
        cut.FindAll("[data-testid=metric-open-quantity]").Should().BeEmpty();
        cut.Find("[data-testid=metric-active-stop]").ParentElement!.TextContent.Should().Contain("Final stop");
        cut.Find("[data-testid=stop-active]").TextContent.Should().Be("Final");
    }

    [Fact]
    public void Criterion_13_an_open_trade_keeps_its_open_quantity_and_active_stop()
    {
        var trade = SeedTrade(closed: false);

        var cut = RenderDetail(trade.Id).Page;

        cut.WaitForAssertion(() => cut.Find("[data-testid=metric-open-quantity]").TextContent.Should().Be("100"));
        cut.Find("[data-testid=metric-active-stop]").ParentElement!.TextContent.Should().Contain("Active stop");
        cut.Find("[data-testid=stop-active]").TextContent.Should().Be("Active");
    }

    [Fact]
    public void Criterion_14_each_save_is_off_until_its_section_changes_and_then_says_unsaved_changes()
    {
        var trade = SeedTrade(closed: false);
        var cut = RenderDetail(trade.Id).Page;
        cut.WaitForElement("[data-testid=save-details]");

        cut.Find("[data-testid=save-details]").HasAttribute("disabled").Should().BeTrue();
        cut.Find("[data-testid=save-targets]").HasAttribute("disabled").Should().BeTrue();
        cut.Find("[data-testid=save-labels]").HasAttribute("disabled").Should().BeTrue();
        cut.FindAll("[data-testid=details-unsaved]").Should().BeEmpty();

        cut.Find("[data-testid=detail-notes]").Change("Trailed the stop under the 9 EMA.");

        cut.WaitForAssertion(() => cut.Find("[data-testid=details-unsaved]").TextContent.Should().Be("Unsaved changes"));
        cut.Find("[data-testid=save-details]").HasAttribute("disabled").Should().BeFalse();
        cut.Find("[data-testid=save-targets]").HasAttribute("disabled").Should().BeTrue("only the changed section can be saved");
    }

    [Fact]
    public void Criterion_15_the_over_100_error_shows_once()
    {
        var rows = TargetRowModel.Rows(3);
        rows[0].Price = 110m;
        rows[0].Percent = 60m;
        rows[1].Price = 120m;
        rows[1].Percent = 60m;

        var cut = Render<TargetsEditor>(p => p
            .Add(x => x.Rows, rows)
            .Add(x => x.Error, "Target %s add up to 120%, which is more than 100%."));

        cut.FindAll("[data-testid=targets-over]").Should().ContainSingle();
        cut.FindAll("[data-testid=targets-error]").Should().BeEmpty("the live line already says the total is over 100%");
    }

    [Fact]
    public async Task Criterion_16_a_delete_confirmation_shows_a_red_delete_button()
    {
        Render<MudPopoverProvider>();
        var provider = Render<MudDialogProvider>();
        var dialogs = Services.GetRequiredService<IDialogService>();

        var answer = provider.InvokeAsync(() => dialogs.ConfirmAsync("Delete fill", "Delete this fill?", "Delete"));

        provider.WaitForElement("[data-testid=confirm-yes]");
        var yes = provider.Find("[data-testid=confirm-yes]");
        yes.ClassList.Should().Contain("mud-button-filled-error");
        yes.TextContent.Trim().Should().Be("Delete");
        await yes.ClickAsync(new());
        (await answer).Should().BeTrue();
    }

    [Fact]
    public void Criterion_18_the_new_trade_form_picks_the_portfolio_of_the_last_trade()
    {
        var first = Portfolios.Seed(UserId, "Swing account", balance: 25_000m);
        var second = Portfolios.Seed(UserId, "Options income", balance: 10_000m);
        Trades.Seed(new Trade(UserId, first.Id, Symbol.Create("MSFT"), TradeDirection.Long, null, Price.Create(100m), null, null, null, T0));
        Trades.Seed(new Trade(UserId, second.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(100m), null, null, null, T0.AddDays(1)));
        Render<MudPopoverProvider>();

        var cut = Render<TradeNew>();

        cut.WaitForAssertion(() => cut.Find("[data-testid=trade-portfolio]").OuterHtml.Should().Contain("Options income"));
    }

    private (IRenderedComponent<MudDialogProvider> Provider, IRenderedComponent<TradeDetail> Page) RenderDetail(Guid id)
    {
        Render<MudPopoverProvider>();
        var provider = Render<MudDialogProvider>();
        var page = Render<TradeDetail>(p => p.Add(x => x.Id, id));
        return (provider, page);
    }

    private Trade SeedTrade(bool closed)
    {
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = new Trade(UserId, portfolio.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(100m), null, null, null, T0);
        trade.AddFill(FillSide.Buy, Quantity.Create(100m), Price.Create(100m), 1m, T0, T0);
        trade.SetInitialStop(Price.Create(95m), T0);
        if (closed)
        {
            trade.AddFill(FillSide.Sell, Quantity.Create(100m), Price.Create(110m), 1m, T0.AddHours(2), T0.AddHours(2));
        }

        return Trades.Seed(trade);
    }
}
