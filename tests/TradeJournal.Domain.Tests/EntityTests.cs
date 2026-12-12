using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Settings;
using TradeJournal.Domain.Users;

namespace TradeJournal.Domain.Tests;

public sealed class EntityTests
{
    [Fact]
    public void User_preferences_default_to_showing_dollar_amounts()
    {
        var id = Guid.NewGuid();
        var prefs = new UserPreferences(id);

        prefs.HideDollarAmounts.Should().BeFalse();
        prefs.OwnerUserId.Should().Be(id);

        prefs.SetHideDollarAmounts(true);
        prefs.HideDollarAmounts.Should().BeTrue();
    }

    [Fact]
    public void User_preferences_require_a_user() =>
        FluentActions.Invoking(() => new UserPreferences(Guid.Empty)).Should().Throw<ArgumentException>();

    [Fact]
    public void App_setting_update_changes_value_and_time()
    {
        var t0 = DateTimeOffset.UtcNow;
        var setting = new AppSetting(AppSettingKeys.TradeTargetCount, "3", t0);

        setting.Update("5", t0.AddMinutes(1));

        setting.Value.Should().Be("5");
        setting.UpdatedAtUtc.Should().Be(t0.AddMinutes(1));
    }

    [Fact]
    public void Audit_entry_is_created_in_utc()
    {
        var local = new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.FromHours(-4));
        var entry = AuditEntry.Create(local, AuditAction.Login, "Authentication", null, null, "a@b.c", null, "{}", null, "c1", "127.0.0.1");

        entry.OccurredAtUtc.Offset.Should().Be(TimeSpan.Zero);
        entry.OccurredAtUtc.Should().Be(local);
    }
}
