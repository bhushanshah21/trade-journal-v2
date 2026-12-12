using MudBlazor;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Portfolios;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>Plan tasks 11 and 12: the portfolios page and dialog (acceptance criteria 2, 7, 8, 10 and 11 in the UI).</summary>
public sealed class PortfoliosPageTests : WebTestContext
{
    public PortfoliosPageTests()
        : base(Roles.User)
    {
    }

    [Fact]
    public void The_empty_state_offers_a_new_portfolio()
    {
        var cut = Render<Portfolios>();

        cut.WaitForAssertion(() => cut.Find("[data-testid=portfolios-empty]").TextContent.Should().Contain("No portfolios yet"));
        cut.FindAll("[data-testid=new-portfolio-empty]").Should().ContainSingle();
    }

    [Fact]
    public void Balances_are_shown_when_amounts_are_not_hidden()
    {
        Portfolios.Seed(UserId, "Main", 25_000m);
        Portfolios.Seed(UserId, "Japan", 1_500_000m, "JPY");

        var cut = Render<Portfolios>();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=balance]").Select(e => e.TextContent.Trim()).Should().BeEquivalentTo("25,000.00", "1,500,000"));
        cut.FindAll("[data-testid=balance-hidden]").Should().BeEmpty();
    }

    [Fact]
    public void With_hiding_on_the_list_says_hidden_and_the_number_is_not_in_the_markup()
    {
        Portfolios.Seed(UserId, "Main", 25_123.45m);
        Preferences.Hide[UserId] = true;

        var cut = Render<Portfolios>();

        cut.WaitForAssertion(() => cut.Find("[data-testid=balance-hidden]").TextContent.Should().Be("Hidden"));
        cut.FindAll("[data-testid=balance]").Should().BeEmpty();
        cut.Markup.Should().NotContain("25,123.45").And.NotContain("25123.45").And.NotContain("25123");
    }

    [Fact]
    public async Task Creating_with_invalid_values_shows_messages_on_the_fields_and_saves_nothing()
    {
        var (provider, cut) = RenderPage();
        cut.WaitForElement("[data-testid=new-portfolio]");

        _ = cut.Find("[data-testid=new-portfolio]").ClickAsync(new());
        provider.WaitForElement("[data-testid=portfolio-name]");
        provider.Find("[data-testid=portfolio-name]").Change("   ");
        provider.Find("[data-testid=portfolio-balance]").Change("0");
        await provider.Find("[data-testid=save-portfolio]").ClickAsync(new());

        provider.WaitForAssertion(() =>
        {
            provider.Markup.Should().Contain("Name is required.");
            provider.Markup.Should().Contain("Starting balance must be more than 0.");
        });
        Portfolios.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Creating_a_valid_portfolio_adds_it_to_the_list()
    {
        var (provider, cut) = RenderPage();
        cut.WaitForElement("[data-testid=new-portfolio]");

        _ = cut.Find("[data-testid=new-portfolio]").ClickAsync(new());
        provider.WaitForElement("[data-testid=portfolio-name]");
        provider.Find("[data-testid=portfolio-name]").Change("Main");
        provider.Find("[data-testid=portfolio-balance]").Change("25000");
        await provider.Find("[data-testid=save-portfolio]").ClickAsync(new());

        cut.WaitForAssertion(() => cut.Find("[data-testid=portfolios-grid]").TextContent.Should().Contain("Main").And.Contain("25,000.00"));
        Portfolios.Items.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Name = "Main", CurrencyCode = "USD", StartingBalance = 25_000m, OwnerUserId = UserId });
    }

    [Fact]
    public async Task With_hiding_on_the_edit_dialog_shows_a_read_only_hidden_balance_and_keeps_the_stored_one()
    {
        var p = Portfolios.Seed(UserId, "Main", 25_123.45m);
        Preferences.Hide[UserId] = true;
        var (provider, cut) = RenderPage();
        cut.WaitForElement("[data-testid=edit-portfolio]");

        _ = cut.Find("[data-testid=edit-portfolio]").ClickAsync(new());
        provider.WaitForElement("[data-testid=portfolio-balance-hidden]");
        provider.Find("[data-testid=portfolio-balance-hidden]").HasAttribute("readonly").Should().BeTrue();
        provider.Markup.Should().Contain("Turn off Hide dollar amounts in Settings to change it.");
        provider.FindAll("[data-testid=portfolio-balance]").Should().BeEmpty();
        provider.Markup.Should().NotContain("25,123.45").And.NotContain("25123");

        provider.Find("[data-testid=portfolio-name]").Change("Renamed");
        await provider.Find("[data-testid=save-portfolio]").ClickAsync(new());

        cut.WaitForAssertion(() => p.Name.Should().Be("Renamed"));
        p.StartingBalance.Should().Be(25_123.45m);
    }

    [Fact]
    public async Task Deleting_asks_first_and_then_soft_deletes()
    {
        var p = Portfolios.Seed(UserId, "Main");
        var (provider, cut) = RenderPage();
        cut.WaitForElement("[data-testid=delete-portfolio]");

        _ = cut.Find("[data-testid=delete-portfolio]").ClickAsync(new());
        provider.WaitForAssertion(() => provider.Markup.Should().Contain("Delete Main? You can restore it from Show deleted."));
        p.IsDeleted.Should().BeFalse("nothing happens before the confirmation");

        var yes = provider.FindAll("button").Single(b => b.TextContent.Trim() == "Delete");
        await yes.ClickAsync(new());

        cut.WaitForAssertion(() => p.IsDeleted.Should().BeTrue());
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=portfolios-empty]").Should().ContainSingle());
    }

    [Fact]
    public async Task Show_deleted_lists_deleted_portfolios_with_restore_and_no_edit()
    {
        var deleted = Portfolios.Seed(UserId, "Old", deleted: true);
        Portfolios.Seed(UserId, "Main");
        var cut = Render<Portfolios>();
        cut.WaitForElement("[data-testid=portfolios-grid]");
        cut.FindAll("[data-testid=restore-portfolio]").Should().BeEmpty();

        cut.Find("[data-testid=show-deleted]").Change(true);

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=restore-portfolio]").Should().ContainSingle());
        cut.FindAll("[data-testid=edit-portfolio]").Should().ContainSingle("only the active portfolio can be edited");
        cut.FindAll("tr.portfolio-deleted").Should().ContainSingle().Which.TextContent.Should().Contain("Old");

        await cut.Find("[data-testid=restore-portfolio]").ClickAsync(new());

        cut.WaitForAssertion(() => deleted.IsDeleted.Should().BeFalse());
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=restore-portfolio]").Should().BeEmpty());
    }

    [Fact]
    public async Task A_restore_into_a_name_clash_shows_the_message_and_changes_nothing()
    {
        var deleted = Portfolios.Seed(UserId, "Main", deleted: true);
        Portfolios.Seed(UserId, "Main");
        var (provider, cut) = RenderPage();
        cut.WaitForElement("[data-testid=portfolios-grid]");
        cut.Find("[data-testid=show-deleted]").Change(true);
        cut.WaitForElement("[data-testid=restore-portfolio]");

        await cut.Find("[data-testid=restore-portfolio]").ClickAsync(new());

        provider.WaitForAssertion(() => Services.GetRequiredService<ISnackbar>().ShownSnackbars
            .Should().Contain(s => s.Message != null && s.Message.Contains("Rename one of them", StringComparison.Ordinal)));
        deleted.IsDeleted.Should().BeTrue();
    }

    private (IRenderedComponent<MudDialogProvider> Provider, IRenderedComponent<Portfolios> Page) RenderPage()
    {
        Render<MudPopoverProvider>();
        var provider = Render<MudDialogProvider>();
        var page = Render<Portfolios>();
        return (provider, page);
    }
}
