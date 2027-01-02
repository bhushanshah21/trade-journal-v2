using Bunit.TestDoubles;
using MudBlazor;
using TradeJournal.Domain.Settings;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Trades;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>Plan tasks 14 to 16: the trades list, the new trade form and the trade page (acceptance criteria 2, 3, 4, 10, 11, 17, 18 in the UI).</summary>
public sealed class TradePagesTests : WebTestContext
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    public TradePagesTests()
        : base(Roles.User)
    {
    }

    [Fact]
    public void Without_a_portfolio_the_list_and_the_form_send_the_user_to_create_one_first()
    {
        var list = Render<Trades>();
        list.WaitForAssertion(() => list.Find("[data-testid=trades-empty]").TextContent.Should().Contain("No trades yet"));
        list.Find("[data-testid=new-trade-empty-needs-portfolio]").GetAttribute("href").Should().Be("/portfolios");
        list.Markup.Should().Contain("Create a portfolio first");

        var form = Render<TradeNew>();
        form.WaitForAssertion(() => form.Find("[data-testid=trade-needs-portfolio]").TextContent.Should().Contain("Create a portfolio first"));
    }

    [Fact]
    public void With_a_portfolio_the_empty_list_offers_a_new_trade()
    {
        Portfolios.Seed(UserId);

        var cut = Render<Trades>();

        cut.WaitForAssertion(() => cut.Find("[data-testid=new-trade-empty]").GetAttribute("href").Should().Be("/trades/new"));
    }

    [Fact]
    public void The_list_shows_the_trades_figures()
    {
        var trade = SeedClosedTrade();

        var cut = Render<Trades>();

        cut.WaitForAssertion(() => cut.Find("[data-testid=trade-symbol]").TextContent.Should().Be("AAPL"));
        cut.Find("[data-testid=trade-symbol]").GetAttribute("href").Should().Be($"/trades/{trade.Id}");
        cut.Find("[data-testid=trade-status]").TextContent.Should().Contain("Closed");
        cut.Find("[data-testid=trade-pnl]").TextContent.Trim().Should().Be("USD +990.00");
        cut.Markup.Should().Contain("1.98R");
    }

    [Fact]
    public void With_hiding_on_the_list_says_hidden_and_the_amount_is_not_in_the_markup()
    {
        SeedClosedTrade();
        Preferences.Hide[UserId] = true;

        var cut = Render<Trades>();

        cut.WaitForAssertion(() => cut.Find("[data-testid=trade-pnl]").TextContent.Trim().Should().Be("Hidden"));
        cut.Markup.Should().NotContain("990.00").And.NotContain("1,000.00");
    }

    [Theory]
    [InlineData(null, 3)]
    [InlineData("5", 5)]
    public void The_new_trade_form_shows_as_many_target_rows_as_the_setting(string? stored, int rows)
    {
        Portfolios.Seed(UserId);
        if (stored is not null)
        {
            Settings.Values[AppSettingKeys.TradeTargetCount] = stored;
        }

        var cut = Render<TradeNew>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=target-row]").Should().HaveCount(rows));
    }

    [Fact]
    public void The_targets_total_runs_and_warns_over_one_hundred_percent()
    {
        Portfolios.Seed(UserId);
        var cut = Render<TradeNew>();
        cut.WaitForElement("[data-testid=target-percent-1]");

        cut.Find("[data-testid=target-percent-1]").Change("60");
        cut.Find("[data-testid=target-percent-2]").Change("50");

        cut.WaitForAssertion(() => cut.Find("[data-testid=targets-total]").TextContent.Should().Contain("110.00%"));
        cut.Find("[data-testid=targets-over]").TextContent.Should().Contain("more than 100%");
    }

    [Fact]
    public async Task Saving_bad_targets_shows_the_message_and_saves_nothing()
    {
        Portfolios.Seed(UserId);
        Render<MudPopoverProvider>();
        var cut = Render<TradeNew>();
        cut.WaitForElement("[data-testid=trade-symbol-input]");
        cut.Find("[data-testid=trade-symbol-input]").Change("AAPL");
        cut.Find("[data-testid=trade-planned-entry]").Change("100");
        cut.Find("[data-testid=target-price-1]").Change("110");

        await cut.Find("[data-testid=save-trade]").ClickAsync(new());

        cut.WaitForAssertion(() => cut.Find("[data-testid=targets-error]").TextContent.Should().Be("T1 needs both a price and a %."));
        Trades.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Saving_a_planned_trade_with_a_live_preview_opens_its_page()
    {
        Portfolios.Seed(UserId, balance: 25_000m);
        Render<MudPopoverProvider>();
        var cut = Render<TradeNew>();
        cut.WaitForElement("[data-testid=trade-symbol-input]");
        cut.Find("[data-testid=trade-symbol-input]").Change("aapl");
        cut.Find("[data-testid=trade-planned-entry]").Change("100");
        cut.Find("[data-testid=trade-initial-stop]").Change("95");
        cut.Find("[data-testid=target-price-1]").Change("110");
        cut.Find("[data-testid=target-percent-1]").Change("50");

        cut.WaitForAssertion(() => cut.Find("[data-testid=target-r-1]").TextContent.Should().Be("2.00R"));
        await cut.Find("[data-testid=save-trade]").ClickAsync(new());

        cut.WaitForAssertion(() => Trades.Items.Should().ContainSingle());
        var trade = Trades.Items.Single();
        trade.Should().BeEquivalentTo(new { Symbol = "AAPL", Status = TradeStatus.Planned, PlannedEntryPrice = 100m });
        trade.Targets.Should().ContainSingle();
        Services.GetRequiredService<BunitNavigationManager>().Uri.Should().EndWith($"/trades/{trade.Id}");
    }

    [Fact]
    public void The_trade_page_shows_the_figures_and_the_stop_history()
    {
        var trade = SeedClosedTrade(moveStop: true);

        var cut = RenderDetail(trade.Id).Page;

        cut.WaitForAssertion(() => cut.Find("[data-testid=metric-net-pnl]").TextContent.Should().Be("+990.00"));
        cut.Find("[data-testid=metric-risk]").TextContent.Should().Be("500.00");
        cut.Find("[data-testid=metric-risk-percent]").TextContent.Should().Be("2.00%");
        cut.Find("[data-testid=metric-size-percent]").TextContent.Should().Be("40.00%");
        cut.Find("[data-testid=metric-r]").TextContent.Should().Be("+1.98R");
        cut.FindAll("[data-testid=fill-row-quantity]").Select(e => e.TextContent).Should().Equal("100", "100");

        cut.FindAll("[data-testid=stop-row]").Should().HaveCount(2);
        cut.FindAll("[data-testid=stop-row]")[0].QuerySelector("[data-testid=stop-initial]").Should().NotBeNull();
        cut.FindAll("[data-testid=stop-row]")[1].QuerySelector("[data-testid=stop-active]").Should().NotBeNull();
    }

    [Fact]
    public void Without_a_stop_the_trade_page_says_no_stop_for_r_and_risk()
    {
        var trade = SeedClosedTrade(withStop: false);

        var cut = RenderDetail(trade.Id).Page;

        cut.WaitForAssertion(() => cut.Find("[data-testid=metric-net-pnl]").TextContent.Should().Be("+990.00"));
        cut.Find("[data-testid=metric-r]").TextContent.Should().Be("No stop");
        cut.Find("[data-testid=metric-risk-percent]").TextContent.Should().Be("No stop");
        cut.Find("[data-testid=metric-risk]").TextContent.Should().Be("No stop");
    }

    [Fact]
    public void With_hiding_on_the_trade_page_says_hidden_and_the_quantities_are_not_in_the_markup()
    {
        var trade = SeedClosedTrade(quantity: 13579m, fees: 3.21m);
        Preferences.Hide[UserId] = true;

        var cut = RenderDetail(trade.Id).Page;

        cut.WaitForAssertion(() => cut.Find("[data-testid=metric-net-pnl]").TextContent.Should().Be("Hidden"));
        cut.FindAll("[data-testid=metric-open-quantity]").Should().BeEmpty("a closed trade has no open quantity tile (ui-fixes 13)");
        cut.Find("[data-testid=metric-risk]").TextContent.Should().Be("Hidden");
        cut.FindAll("[data-testid=fill-row-quantity]").Should().OnlyContain(e => e.TextContent == "Hidden");
        cut.Find("[data-testid=metric-pnl-percent]").TextContent.Should().EndWith("%");
        cut.Find("[data-testid=metric-r]").TextContent.Should().EndWith("R");
        cut.Markup.Should().NotContain("13579").And.NotContain("13,579").And.NotContain("3.21");
    }

    [Fact]
    public void Existing_targets_above_the_setting_keep_their_rows()
    {
        Settings.Values[AppSettingKeys.TradeTargetCount] = "5";
        var portfolio = Portfolios.Seed(UserId);
        var trade = NewTrade(portfolio.Id);
        trade.SetTargets([Target(1, 110m, 20m), Target(2, 115m, 20m), Target(3, 120m, 20m), Target(4, 125m, 20m), Target(5, 130m, 20m)], 5, T0);
        Trades.Seed(trade);
        Settings.Values[AppSettingKeys.TradeTargetCount] = "3";

        var cut = RenderDetail(trade.Id).Page;

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=target-row]").Should().HaveCount(5));
    }

    [Fact]
    public async Task Editing_a_fill_while_hidden_shows_hidden_fields_and_keeps_the_stored_quantity_and_fees()
    {
        var trade = SeedClosedTrade(quantity: 100m, fees: 2.5m);
        Preferences.Hide[UserId] = true;
        var (provider, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=edit-fill]");

        _ = page.FindAll("[data-testid=edit-fill]")[0].ClickAsync(new());
        provider.WaitForElement("[data-testid=fill-quantity-hidden]");
        provider.FindAll("[data-testid=fill-quantity]").Should().BeEmpty();
        provider.FindAll("[data-testid=fill-fees-hidden]").Should().ContainSingle();
        provider.Find("[data-testid=fill-price]").Change("101");
        await provider.Find("[data-testid=save-fill]").ClickAsync(new());

        provider.WaitForAssertion(() => Trades.Items.Single().Fills[0].Price.Should().Be(101m));
        Trades.Items.Single().Fills[0].Should().BeEquivalentTo(new { Quantity = 100m, Fees = 2.5m });
    }

    [Fact]
    public async Task An_exit_can_close_the_position_by_percent()
    {
        var portfolio = Portfolios.Seed(UserId);
        var trade = NewTrade(portfolio.Id);
        trade.AddFill(FillSide.Buy, Quantity.Create(150m), Price.Create(100m), 0m, T0, T0);
        Trades.Seed(trade);
        var (provider, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=add-exit]");

        _ = page.Find("[data-testid=add-exit]").ClickAsync(new());
        provider.WaitForElement("[data-testid=fill-close-position]");
        await provider.Find("[data-testid=fill-close-position]").ClickAsync(new());
        provider.Find("[data-testid=fill-percent]").GetAttribute("value").Should().Be("100");
        provider.Find("[data-testid=fill-price]").Change("110");
        await provider.Find("[data-testid=save-fill]").ClickAsync(new());

        provider.WaitForAssertion(() => Trades.Items.Single().Status.Should().Be(TradeStatus.Closed));
        Trades.Items.Single().Fills[1].Quantity.Should().Be(150m);
    }

    [Fact]
    public void A_trade_that_doesnt_exist_says_so()
    {
        var cut = RenderDetail(Guid.NewGuid()).Page;

        cut.WaitForAssertion(() => cut.Find("[data-testid=trade-missing]").TextContent.Should().Be("This trade no longer exists."));
    }

    private (IRenderedComponent<MudDialogProvider> Provider, IRenderedComponent<TradeDetail> Page) RenderDetail(Guid id)
    {
        Render<MudPopoverProvider>();
        var provider = Render<MudDialogProvider>();
        var page = Render<TradeDetail>(p => p.Add(x => x.Id, id));
        return (provider, page);
    }

    private Trade SeedClosedTrade(decimal quantity = 100m, decimal fees = 5m, bool moveStop = false, bool withStop = true)
    {
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = NewTrade(portfolio.Id);
        trade.AddFill(FillSide.Buy, Quantity.Create(quantity), Price.Create(100m), fees, T0, T0);
        if (withStop)
        {
            trade.SetInitialStop(Price.Create(95m), T0);
        }

        if (moveStop)
        {
            trade.MoveStop(Price.Create(98m), T0.AddMinutes(30));
        }

        trade.AddFill(FillSide.Sell, Quantity.Create(quantity), Price.Create(110m), fees, T0.AddHours(2), T0.AddHours(2));
        return Trades.Seed(trade);
    }

    private Trade NewTrade(Guid portfolioId) =>
        new(UserId, portfolioId, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(100m), null, null, null, T0);

    private static TargetInput Target(int number, decimal price, decimal percent) => new(number, Price.Create(price), TargetPercent.Create(percent));
}
