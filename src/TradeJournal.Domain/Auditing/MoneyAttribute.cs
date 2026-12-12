namespace TradeJournal.Domain.Auditing;

/// <summary>
/// The property holds a dollar amount. When the owner of the data hides dollar amounts,
/// it is replaced with null before it leaves the Application layer (including in the audit viewer).
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public sealed class MoneyAttribute : Attribute
{
}
