using TradeJournal.Domain.Auditing;

namespace TradeJournal.Domain.Settings;

/// <summary>An admin setting stored as a key and a string value. Changes are audited as SettingChanged.</summary>
public sealed class AppSetting : IAuditable
{
    private AppSetting()
    {
    }

    public AppSetting(string key, string value, DateTimeOffset updatedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Key = key;
        Value = value ?? throw new ArgumentNullException(nameof(value));
        UpdatedAtUtc = updatedAtUtc;
    }

    public string Key { get; private set; } = string.Empty;

    public string Value { get; private set; } = string.Empty;

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public void Update(string value, DateTimeOffset updatedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
        UpdatedAtUtc = updatedAtUtc;
    }
}
