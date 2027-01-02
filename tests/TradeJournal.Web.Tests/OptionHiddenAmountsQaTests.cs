using MudBlazor;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Trades;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>
/// Added by QA for the options feature: criterion 12 says that with hiding on, neither the list nor the trade page leaks
/// an option's contracts, fees or any dollar figure scaled by the multiplier. The developer's page test checks contracts
/// and fees on the trade page; these check the list too, and the multiplied P&amp;L and risk on both. GUIDs are taken out of the markup first, because a random id can hold
/// the digits of a hidden number.
/// </summary>
public sealed class OptionHiddenAmountsQaTests : WebTestContext
{
    /// <summary>Monday 2026-12-14 10:00 in New York.</summary>
    private static readonly DateTimeOffset FirstBuy = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Now = new(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);

    // 4,817 contracts bought at 5.00 and sold at 6.00, 3.21 fees each side, 3.00 stop, multiplier 100:
    // gross 481,700.00, net 481,693.58, fees 6.42, entry cost 2,408,500.00, initial risk 963,400.00.
    private static readonly string[] HiddenNumbers =
    [
        "4817", "4,817", "3.21", "6.42", "481,700", "481700", "481,693", "481693", "2,408,500", "2408500", "963,400", "963400",
    ];

    public OptionHiddenAmountsQaTests()
        : base(Roles.User)
    {
    }

    [Fact]
    public void Criterion_12_with_hiding_on_the_list_hides_an_options_multiplied_pnl_and_the_markup_has_no_hidden_number()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        SeedClosedLongCall(portfolio.Id);
        Preferences.Hide[UserId] = true;

        var cut = Render<Trades>();

        cut.WaitForAssertion(() => cut.Find("[data-testid=trade-pnl]").TextContent.Trim().Should().Be("Hidden"));
        cut.Find("[data-testid=trade-symbol]").TextContent.Trim().Should().Be("AAPL 2027-01-15 200 C");
        cut.Markup.Should().Contain("20.00%", "P&L % still shows while amounts are hidden");
        foreach (var number in HiddenNumbers)
        {
            HiddenMarkup.WithoutGuids(cut.Markup).Should().NotContain(number);
        }
    }

    [Fact]
    public void Criterion_12_with_hiding_on_the_trade_page_hides_the_multiplied_pnl_fees_and_risk_and_the_markup_has_no_hidden_number()
    {
        Clock.UtcNow = Now;
        var portfolio = Portfolios.Seed(UserId, balance: 25_000m);
        var trade = SeedClosedLongCall(portfolio.Id);
        Preferences.Hide[UserId] = true;

        Render<MudPopoverProvider>();
        Render<MudDialogProvider>();
        var cut = Render<TradeDetail>(p => p.Add(x => x.Id, trade.Id));

        cut.WaitForAssertion(() => cut.Find("[data-testid=metric-net-pnl]").TextContent.Should().Be("Hidden"));
        cut.Find("[data-testid=metric-gross-pnl]").TextContent.Should().Be("Hidden");
        cut.Find("[data-testid=metric-fees]").TextContent.Should().Be("Hidden");
        cut.Find("[data-testid=metric-risk]").TextContent.Should().Be("Hidden");
        cut.FindAll("[data-testid=metric-open-quantity]").Should().BeEmpty("a closed trade has no open quantity tile (ui-fixes 13)");
        cut.Find("[data-testid=metric-pnl-percent]").TextContent.Should().Be("+20.00%");
        cut.Find("[data-testid=metric-avg-entry]").TextContent.Should().Be("5.00");
        cut.Find("[data-testid=metric-avg-exit]").TextContent.Should().Be("6.00");
        cut.Find("[data-testid=metric-r]").TextContent.Should().Be("+0.50R");
        foreach (var number in HiddenNumbers)
        {
            HiddenMarkup.WithoutGuids(cut.Markup).Should().NotContain(number);
        }
    }

    private Trade SeedClosedLongCall(Guid portfolioId)
    {
        var contract = new OptionContract(OptionType.Call, Strike.Create(200m), OptionExpiration.Create(new DateOnly(2027, 1, 15), Now), ContractMultiplier.Create(100));
        var trade = new Trade(UserId, portfolioId, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(5m), null, null, null, FirstBuy,
            InstrumentType.Option, contract);
        trade.SetInitialStop(Price.Create(3m), FirstBuy);
        trade.AddFill(FillSide.Buy, Quantity.Create(4817m), Price.Create(5m), 3.21m, FirstBuy, Now);
        trade.AddFill(FillSide.Sell, Quantity.Create(4817m), Price.Create(6m), 3.21m, FirstBuy.AddHours(2), Now);
        return Trades.Seed(trade);
    }
}
