using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Admin;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>Acceptance criterion 7 at the component level.</summary>
public sealed class AdminSettingsPageTests : WebTestContext
{
    public AdminSettingsPageTests()
        : base(Roles.Admin)
    {
    }

    [Theory]
    [InlineData("0")]
    [InlineData("11")]
    public void Out_of_range_values_show_a_validation_message_and_are_not_saved(string value)
    {
        var cut = Render<AdminSettings>();
        cut.WaitForElement("input");

        cut.Find("input").Input(value);
        cut.Find("[data-testid=save-target-count]").Click();

        cut.WaitForAssertion(() =>
            cut.Find("[data-testid=target-count-error]").TextContent.Should().Contain("must be between 1 and 10"));
        Settings.Values.Should().BeEmpty();
    }

    [Fact]
    public void A_value_in_range_is_saved()
    {
        var cut = Render<AdminSettings>();
        cut.WaitForElement("input");

        cut.Find("input").Input("5");
        cut.Find("[data-testid=save-target-count]").Click();

        cut.WaitForAssertion(() => Settings.Values.Should().ContainKey("TradeTargetCount").WhoseValue.Should().Be("5"));
        cut.FindAll("[data-testid=target-count-error]").Should().BeEmpty();
    }

    [Fact]
    public void Shows_the_current_value_and_the_note_about_existing_trades()
    {
        Settings.Values["TradeTargetCount"] = "4";

        var cut = Render<AdminSettings>();

        cut.WaitForAssertion(() => cut.Find("input").GetAttribute("value").Should().Be("4"));
        cut.Markup.Should().Contain("doesn't change existing trades");
    }
}
