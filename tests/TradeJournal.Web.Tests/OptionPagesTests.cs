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
        cut.WaitForAssertion(() => cut.Find("[data-testid=target-r-1]").TextContent.Should().Be("1.5R"));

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
        trade.DisplayName.Should().Be("AAPL 15 Jan 2027 200 C");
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
            .BeEquivalentTo("AAPL 15 Jan 2027 200 C", "SPY 11 Dec 2026 500 P", "QQQ 11 Dec 2026 500 P"));
        var chip = cut.Find("[data-testid=trade-past-expiration]");
        chip.TextContent.Should().Contain("Past expiration");
        chip.Closest("tr")!.QuerySelector("[data-testid=trade-symbol]")!.GetAttribute("href").Should().Be($"/trades/{pastPut.Id}");
        cut.FindAll("[data-testid=trade-past-expiration]").Should().ContainSingle("a closed option past its expiration has no chip");
        cut.FindAll("[data-testid=trade-dte]").Should().BeEmpty("the DTE column is hidden by default");

        cut.Find("[data-testid=show-dte]").Change(true);

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-dte]").Select(e => e.TextContent).Should().Contain("32"));

        cut.Find("[data-testid=filter-instrument-stocks]").Click();
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=trade-symbol]").Select(e => e.TextContent.Trim()).Should().Equal("MSFT"));
    }

    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    /// <summary>Tuesday 2026-12-15, after the puts' expiration on Friday 2026-12-11.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);

    /// <summary>Monday 2026-12-14 10:00 in New York.</summary>
    private static readonly DateTimeOffset FirstBuy = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);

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

    /// <summary>A short 500 put that expired on 2026-12-11, 1 contract sold at 4.00 on 2026-12-07 with an 8.00 stop.</summary>
    private Trade SeedShortPut(Guid portfolioId, string symbol)
    {
        var contract = new OptionContract(OptionType.Put, Strike.Create(500m), OptionExpiration.Create(new DateOnly(2026, 12, 11), Now), ContractMultiplier.Create(100));
        var trade = new Trade(UserId, portfolioId, Symbol.Create(symbol), TradeDirection.Short, null, null, null, null, null, T0, InstrumentType.Option, contract);
        trade.AddFill(FillSide.Sell, Quantity.Create(1m), Price.Create(4m), 0m, T0, Now);
        trade.SetInitialStop(Price.Create(8m), T0);
        return Trades.Seed(trade);
    }
}
