namespace TradeJournal.Domain.Auditing;

public enum AuditAction
{
    Create,
    Update,
    Delete,
    Login,
    Logout,
    LoginFailed,
    RoleAdded,
    RoleRemoved,
    SettingChanged,
    Restore,
}
