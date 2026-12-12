namespace TradeJournal.Domain.Auditing;

/// <summary>The property is never written to audit before/after JSON (for example secrets).</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public sealed class AuditIgnoreAttribute : Attribute
{
}
