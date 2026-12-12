using TradeJournal.Application.Preferences;
using TradeJournal.Application.Tests.Support;

namespace TradeJournal.Application.Tests;

/// <summary>Acceptance criterion 8: "hide dollar amounts" is scoped to the current user.</summary>
public sealed class PreferencesTests
{
    [Fact]
    public async Task Setting_hide_dollar_amounts_changes_only_the_current_user()
    {
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();
        var harness = new AppHarness(FakeCurrentUser.User(me));
        harness.Preferences.Hide[other] = false;

        await harness.Dispatcher.Send(new SetHideDollarAmountsCommand(true));

        harness.Preferences.Hide[me].Should().BeTrue();
        harness.Preferences.Hide[other].Should().BeFalse();
        (await harness.Dispatcher.Send(new GetMyPreferencesQuery())).HideDollarAmounts.Should().BeTrue();
    }

    [Fact]
    public async Task Another_users_preference_is_never_returned()
    {
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();
        var harness = new AppHarness(FakeCurrentUser.User(me));
        harness.Preferences.Hide[other] = true;

        (await harness.Dispatcher.Send(new GetMyPreferencesQuery())).HideDollarAmounts.Should().BeFalse();
    }
}
