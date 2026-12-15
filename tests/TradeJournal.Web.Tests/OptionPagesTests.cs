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
}
