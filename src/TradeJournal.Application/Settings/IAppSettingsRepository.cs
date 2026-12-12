namespace TradeJournal.Application.Settings;

public interface IAppSettingsRepository
{
    Task<string?> GetValueAsync(string key, CancellationToken cancellationToken);

    /// <summary>Creates or updates the setting. The change is audited as SettingChanged in the same save.</summary>
    Task SetValueAsync(string key, string value, CancellationToken cancellationToken);
}
