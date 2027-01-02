using Bunit.TestDoubles;
using MudBlazor;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Trades;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>Options plan tasks 10 to 12: the new trade form, the trades list and the trade page for options (criteria 5, 6, 7, 9, 12, 14, 15, 16 in the UI).</summary>
public sealed class OptionPagesTests : WebTestContext
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    /// <summary>Tuesday 2026-12-15, after the puts' expiration on Friday 2026-12-11.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);

    /// <summary>Monday 2026-12-14 10:00 in New York.</summary>
    private static readonly DateTimeOffset FirstBuy = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);

    public OptionPagesTests()
        : base(Roles.User)
    {
    }

    [Fact]
    public void Criterion_16_picking_option_shows_the_contract_fields_relabels_the_form_and_previews_notional_percent()
    {
        Portfolios.Seed(UserId, balance: 25_000m);
        Render<MudPopoverProvider>();
        var cut = Render<TradeNew>();
        cut.WaitForElement("[data-testid=instrument-option]");
        cut.FindAll("[data-testid=option-contract]").Should().BeEmpty();
        cut.FindAll("[data-testid=preview-notional]").Should().BeEmpty();

        cut.Find("[data-testid=instrument-option]").Click();

        cut.WaitForElement("[data-testid=option-contract]");
        cut.Find("[data-testid=option-multiplier]").GetAttribute("value").Should().Be("100");
        cut.Find("[data-testid=option-strike]").Change("200");
        cut.Find("[data-testid=trade-planned-entry]").Change("5");
        cut.Find("[data-testid=trade-initial-stop]").Change("3");
        cut.Find("[data-testid=trade-entered]").Change(true);
        cut.WaitForElement("[data-testid=fill-quantity]");
        cut.Markup.Should().Contain("Contracts").And.Contain("Planned premium").And.Contain("Premium");
        cut.Markup.Should().NotContain("Shares bought");
        cut.Find("[data-testid=fill-quantity]").Change("2");
        cut.Find("[data-testid=fill-price]").Change("5");

        cut.WaitForAssertion(() => cut.Find("[data-testid=preview-notional]").TextContent.Should().Be("160.00%"));
        cut.Find("[data-testid=preview-risk]").TextContent.Should().Be("1.60%");
        cut.Find("[data-testid=preview-size]").TextContent.Should().Be("4.00%");
        cut.Find("[data-testid=trade-preview]").TextContent.Should().NotContain("1,000").And.NotContain("400").And.NotContain("$");
    }

    [Fact]
    public async Task Criterion_1_saving_a_planned_long_call_stores_the_contract_and_opens_its_page()
    {
        Portfolios.Seed(UserId, balance: 25_000m);
        Render<MudPopoverProvider>();
        var cut = Render<TradeNew>();
        cut.WaitForElement("[data-testid=instrument-option]");
        cut.Find("[data-testid=instrument-option]").Click();
        cut.WaitForElement("[data-testid=option-strike]");
        cut.Find("[data-testid=trade-symbol-input]").Change("aapl");
        cut.Find("[data-testid=option-strike]").Change("200");
        cut.Find("[data-testid=option-expiration]").Change("2027-01-15");
        cut.Find("[data-testid=trade-planned-entry]").Change("5");
        cut.Find("[data-testid=trade-initial-stop]").Change("3");
        cut.Find("[data-testid=target-price-1]").Change("8");
        cut.Find("[data-testid=target-percent-1]").Change("50");
        cut.WaitForAssertion(() => cut.Find("[data-testid=target-r-1]").TextContent.Should().Be("1.50R"));

        await cut.Find("[data-testid=save-trade]").ClickAsync(new());

        cut.WaitForAssertion(() => Trades.Items.Should().ContainSingle());
        var trade = Trades.Items.Single();
        trade.Should().BeEquivalentTo(new
        {
            Instrument = InstrumentType.Option,
            OptionType = (OptionType?)OptionType.Call,
            StrikePrice = (decimal?)200m,
            ExpirationDate = (DateOnly?)new DateOnly(2027, 1, 15),
            Multiplier = 100,
            Status = TradeStatus.Planned,
        });
        trade.DisplayName.Should().Be("AAPL 2027-01-15 200 C");
        Services.GetRequiredService<BunitNavigationManager>().Uri.Should().EndWith($"/trades/{trade.Id}");
    }

    [Fact]
    public async Task Criterion_9_an_option_without_a_strike_is_refused_on_the_strike_field_and_nothing_is_saved()
    {
        Portfolios.Seed(UserId);
        Render<MudPopoverProvider>();
        var cut = Render<TradeNew>();
        cut.WaitForElement("[data-testid=instrument-option]");
        cut.Find("[data-testid=instrument-option]").Click();
        cut.WaitForElement("[data-testid=option-strike]");
        cut.Find("[data-testid=trade-symbol-input]").Change("AAPL");
        cut.Find("[data-testid=option-expiration]").Change("2027-01-15");
        cut.Find("[data-testid=option-multiplier]").Change("0");

        await cut.Find("[data-testid=save-trade]").ClickAsync(new());

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Strike is required."));
        cut.Markup.Should().Contain("Multiplier must be a whole number from 1 to 10,000.");
        Trades.Items.Should().BeEmpty();
    }

    [Fact]
    public void Criteria_14_and_15_the_options_filter_shows_contract_labels_the_past_expiration_chip_and_dte_on_request()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var stock = new Trade(UserId, portfolio.Id, Symbol.Create("MSFT"), TradeDirection.Long, null, Price.Create(100m), null, null, null, T0);
        stock.AddFill(FillSide.Buy, Quantity.Create(10m), Price.Create(100m), 0m, T0, T0);
        Trades.Seed(stock);
        SeedLongCall(portfolio.Id);
        var pastPut = SeedShortPut(portfolio.Id, "SPY");
        var expiredPut = SeedShortPut(portfolio.Id, "QQQ");
        expiredPut.CloseAsExpired(Now);

        var cut = Render<Trades>();
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Should().HaveCount(4));
        cut.Find("[data-testid=filter-instrument-options]").Click();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Select(e => e.TextContent.Trim()).Should()
            .BeEquivalentTo("AAPL 2027-01-15 200 C", "SPY 2026-12-11 500 P", "QQQ 2026-12-11 500 P"));
        var chip = cut.Find("[data-testid=trade-past-expiration]");
        chip.GetAttribute("aria-label").Should().Be("Past expiration");
        chip.Closest("tr")!.QuerySelector("[data-testid=trade-symbol]")!.GetAttribute("href").Should().Be($"/trades/{pastPut.Id}");
        cut.FindAll("[data-testid=trade-past-expiration]").Should().ContainSingle("a closed option past its expiration has no chip");
        cut.FindAll("[data-testid=trade-dte]").Should().BeEmpty("the DTE column is hidden by default");

        cut.Find("[data-testid=show-dte]").Change(true);

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-dte]").Select(e => e.TextContent).Should().Contain("31"));

        cut.Find("[data-testid=filter-instrument-stocks]").Click();
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Select(e => e.TextContent.Trim()).Should().Equal("MSFT"));
    }

    [Fact]
    public void Criteria_14_and_15_the_trade_page_shows_the_contract_days_to_expiration_notional_percent_and_option_sides()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = SeedLongCall(portfolio.Id);

        var cut = RenderDetail(trade.Id).Page;

        cut.WaitForAssertion(() => cut.Find("[data-testid=trade-title]").TextContent.Should().Be("AAPL 2027-01-15 200 C"));
        cut.Find("[data-testid=trade-option-type-chip]").TextContent.Should().Contain("Call");
        cut.Find("[data-testid=trade-dte-chip]").TextContent.Should().Contain("31 DTE", "days left from today (ui-fixes 3)");
        cut.FindAll("[data-testid=trade-past-expiration]").Should().BeEmpty();
        cut.Find("[data-testid=metric-dte]").TextContent.Should().Be("31");
        cut.Find("[data-testid=contract-dte-at-entry]").TextContent.Should().Contain("DTE at entry: 32");
        cut.Find("[data-testid=metric-notional-percent]").TextContent.Should().Be("160.00%");
        cut.Find("[data-testid=metric-open-quantity]").TextContent.Should().Be("2");
        cut.Find("[data-testid=metric-risk]").TextContent.Should().Be("400.00");
        cut.Find("[data-testid=metric-risk-percent]").TextContent.Should().Be("1.60%");
        cut.Find("[data-testid=fill-row-side]").TextContent.Should().Be("Buy to open");
        cut.Find("[data-testid=fill-row-reason]").TextContent.Should().Be("Trade");
        cut.Find("[data-testid=close-as-expired]").HasAttribute("disabled").Should().BeTrue("the option hasn't expired yet");
        cut.Find("[data-testid=contract-locked]").TextContent.Should().Be("The contract can't change once the trade has fills.");
        cut.FindAll("[data-testid=save-contract]").Should().BeEmpty();
    }

    [Fact]
    public async Task Criterion_5_close_as_expired_is_enabled_after_expiration_and_closes_the_trade_at_zero()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = SeedShortPut(portfolio.Id, "SPY");
        var (provider, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=close-as-expired]");
        page.Find("[data-testid=trade-past-expiration]").TextContent.Should().Contain("Past expiration");
        page.Find("[data-testid=close-as-expired]").HasAttribute("disabled").Should().BeFalse();

        _ = page.Find("[data-testid=close-as-expired]").ClickAsync(new());
        provider.WaitForAssertion(() => provider.FindAll("button").Should().Contain(b => b.TextContent.Contains("Close as expired")));
        await provider.FindAll("button").First(b => b.TextContent.Contains("Close as expired")).ClickAsync(new());

        page.WaitForAssertion(() => Trades.Items.Single().Status.Should().Be(TradeStatus.Closed));
        Trades.Items.Single().Fills[^1].Should().BeEquivalentTo(new { Side = FillSide.Buy, Price = 0m, Quantity = 1m, Reason = FillReason.Expired });
        page.WaitForAssertion(() => page.FindAll("[data-testid=fill-row-reason]").Select(e => e.TextContent).Should().Equal("Trade", "Expired"));
        page.FindAll("[data-testid=fill-row-side]").Select(e => e.TextContent).Should().Equal("Sell to open", "Buy to close");
        page.FindAll("[data-testid=edit-fill]").Should().ContainSingle("an expiry fill can't be edited, only deleted");
        page.Find("[data-testid=metric-net-pnl]").TextContent.Should().Be("+400.00");
        page.FindAll("[data-testid=close-as-expired]").Should().BeEmpty();
    }

    [Fact]
    public async Task Criterion_7_the_exit_dialog_offers_exercised_for_a_long_option_and_saves_the_reason()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = SeedLongCall(portfolio.Id);
        var (provider, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=add-exit]");

        _ = page.Find("[data-testid=add-exit]").ClickAsync(new());
        provider.WaitForElement("[data-testid=fill-reason]");
        provider.Find("[data-testid=fill-reason-trade]").Should().NotBeNull();
        provider.FindAll("[data-testid=fill-reason-assigned]").Should().BeEmpty();
        provider.Markup.Should().Contain("Sell to close").And.Contain("Contracts").And.Contain("Premium");
        provider.Find("[data-testid=fill-reason-exercised]").Click();
        await provider.Find("[data-testid=fill-close-position]").ClickAsync(new());
        provider.Find("[data-testid=fill-price]").Change("12");
        await provider.Find("[data-testid=save-fill]").ClickAsync(new());

        provider.WaitForAssertion(() => Trades.Items.Single().Status.Should().Be(TradeStatus.Closed));
        Trades.Items.Single().Fills[^1].Should().BeEquivalentTo(new { Side = FillSide.Sell, Quantity = 2m, Price = 12m, Reason = FillReason.Exercised });
    }

    [Fact]
    public void Criterion_7_the_exit_dialog_offers_assigned_for_a_short_option_and_no_reason_for_an_entry()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = SeedShortPut(portfolio.Id, "SPY", new DateOnly(2027, 1, 15));
        var (provider, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=add-exit]");

        _ = page.Find("[data-testid=add-exit]").ClickAsync(new());
        provider.WaitForElement("[data-testid=fill-reason]");
        provider.Find("[data-testid=fill-reason-assigned]").Should().NotBeNull();
        provider.FindAll("[data-testid=fill-reason-exercised]").Should().BeEmpty();
        provider.FindAll("[data-testid=fill-reason-expired]").Should().BeEmpty("Expired comes only from Close as expired");
        provider.Find("[data-testid=cancel-fill]").Click();

        _ = page.Find("[data-testid=add-fill]").ClickAsync(new());
        provider.WaitForElement("[data-testid=save-fill]");
        provider.FindAll("[data-testid=fill-reason]").Should().BeEmpty("an entry has no reason");
        provider.Markup.Should().Contain("Sell to open");
    }

    [Fact]
    public async Task Criterion_8_a_planned_options_contract_can_be_changed_on_its_page()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var contract = new OptionContract(OptionType.Call, Strike.Create(200m), OptionExpiration.Create(new DateOnly(2027, 1, 15), Now), ContractMultiplier.Create(100));
        var trade = Trades.Seed(new Trade(UserId, portfolio.Id, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(5m), null, null, null, Now,
            InstrumentType.Option, contract));
        var page = RenderDetail(trade.Id).Page;
        page.WaitForElement("[data-testid=save-contract]");
        page.FindAll("[data-testid=contract-locked]").Should().BeEmpty();
        page.FindAll("[data-testid=close-as-expired]").Should().BeEmpty("a planned option has nothing to close");

        page.Find("[data-testid=contract-strike]").Change("210");
        page.Find("[data-testid=contract-expiration]").Change("2027-02-19");
        await page.Find("[data-testid=save-contract]").ClickAsync(new());

        page.WaitForAssertion(() => page.Find("[data-testid=trade-title]").TextContent.Should().Be("AAPL 2027-02-19 210 C"));
        Trades.Items.Single().Should().BeEquivalentTo(new { StrikePrice = (decimal?)210m, ExpirationDate = (DateOnly?)new DateOnly(2027, 2, 19) });
    }

    [Fact]
    public void Criterion_12_with_hiding_on_an_option_trade_page_says_hidden_and_the_contracts_and_fees_are_not_in_the_markup()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = SeedLongCall(portfolio.Id, contracts: 4817m, fees: 3.21m);
        Preferences.Hide[UserId] = true;

        var cut = RenderDetail(trade.Id).Page;

        cut.WaitForAssertion(() => cut.Find("[data-testid=metric-open-quantity]").TextContent.Should().Be("Hidden"));
        cut.Find("[data-testid=metric-risk]").TextContent.Should().Be("Hidden");
        cut.Find("[data-testid=metric-fees]").TextContent.Should().Be("Hidden");
        cut.FindAll("[data-testid=fill-row-quantity]").Should().OnlyContain(e => e.TextContent == "Hidden");
        cut.FindAll("[data-testid=fill-row-fees]").Should().OnlyContain(e => e.TextContent == "Hidden");
        cut.Find("[data-testid=metric-notional-percent]").TextContent.Should().EndWith("%");
        cut.Find("[data-testid=metric-size-percent]").TextContent.Should().EndWith("%");
        cut.Find("[data-testid=metric-dte]").TextContent.Should().Be("31");
        cut.Find("[data-testid=contract-dte-at-entry]").TextContent.Should().Contain("DTE at entry: 32");
        cut.Find("[data-testid=trade-title]").TextContent.Should().Be("AAPL 2027-01-15 200 C");
        HiddenMarkup.WithoutGuids(cut.Markup).Should().NotContain("4817").And.NotContain("4,817").And.NotContain("3.21");
    }

    [Fact]
    public async Task D1_criterion_9_close_as_expired_tooltip_and_confirmation_mention_the_last_fill_time_without_contract_counts()
    {
        const string Timing = "at 0.00 at 4:00 PM New York on the expiration date, or at the last fill's time if later.";
        Clock.UtcNow = Now;
        Preferences.Hide[UserId] = true;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = SeedShortPut(portfolio.Id, "SPY");
        var (provider, page) = RenderDetail(trade.Id);
        page.WaitForElement("[data-testid=close-as-expired]");

        var tooltip = page.FindComponents<MudTooltip>().Single(t => t.Markup.Contains("close-as-expired", StringComparison.Ordinal));
        tooltip.Instance.Text.Should().Be("Buys or sells the open contracts " + Timing);

        _ = page.Find("[data-testid=close-as-expired]").ClickAsync(new());
        provider.WaitForAssertion(() => provider.Find(".mud-dialog").TextContent.Should().Contain("The open contracts close " + Timing));
        provider.Find(".mud-dialog").TextContent.Should().NotContain("1 contract");
        await provider.FindAll("button").First(b => b.TextContent.Trim() == "Cancel").ClickAsync(new());

        Trades.Items.Single().Status.Should().Be(TradeStatus.Open);
    }

    private (IRenderedComponent<MudDialogProvider> Provider, IRenderedComponent<TradeDetail> Page) RenderDetail(Guid id)
    {
        Render<MudPopoverProvider>();
        var provider = Render<MudDialogProvider>();
        var page = Render<TradeDetail>(p => p.Add(x => x.Id, id));
        return (provider, page);
    }

    /// <summary>A long AAPL 200 call expiring 2027-01-15, planned at 5.00 with a 3.00 stop, 2 contracts bought on 2026-12-14.</summary>
    private Trade SeedLongCall(Guid portfolioId, decimal contracts = 2m, decimal fees = 0m)
    {
        var contract = new OptionContract(OptionType.Call, Strike.Create(200m), OptionExpiration.Create(new DateOnly(2027, 1, 15), Now), ContractMultiplier.Create(100));
        var trade = new Trade(UserId, portfolioId, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(5m), null, null, null, FirstBuy,
            InstrumentType.Option, contract);
        trade.SetInitialStop(Price.Create(3m), FirstBuy);
        trade.AddFill(FillSide.Buy, Quantity.Create(contracts), Price.Create(5m), fees, FirstBuy, Now);
        return Trades.Seed(trade);
    }

    /// <summary>A short 500 put, by default expired on 2026-12-11, 1 contract sold at 4.00 on 2026-12-07 with an 8.00 stop.</summary>
    private Trade SeedShortPut(Guid portfolioId, string symbol, DateOnly? expiration = null)
    {
        var contract = new OptionContract(OptionType.Put, Strike.Create(500m), OptionExpiration.Create(expiration ?? new DateOnly(2026, 12, 11), Now), ContractMultiplier.Create(100));
        var trade = new Trade(UserId, portfolioId, Symbol.Create(symbol), TradeDirection.Short, null, null, null, null, null, T0, InstrumentType.Option, contract);
        trade.AddFill(FillSide.Sell, Quantity.Create(1m), Price.Create(4m), 0m, T0, Now);
        trade.SetInitialStop(Price.Create(8m), T0);
        return Trades.Seed(trade);
    }
}
