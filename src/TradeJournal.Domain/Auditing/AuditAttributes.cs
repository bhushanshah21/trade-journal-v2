using System.Collections.Concurrent;
using System.Reflection;

namespace TradeJournal.Domain.Auditing;

/// <summary>Discovery helpers for <see cref="AuditIgnoreAttribute"/> and <see cref="MoneyAttribute"/>.</summary>
public static class AuditAttributes
{
    private static readonly ConcurrentDictionary<Type, IReadOnlySet<string>> IgnoredCache = new();
    private static readonly ConcurrentDictionary<Type, IReadOnlySet<string>> MoneyCache = new();

    public static bool IsAuditIgnored(PropertyInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return Attribute.IsDefined(property, typeof(AuditIgnoreAttribute), inherit: true);
    }

    public static bool IsMoney(PropertyInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return Attribute.IsDefined(property, typeof(MoneyAttribute), inherit: true);
    }

    /// <summary>Names of public instance properties marked <see cref="AuditIgnoreAttribute"/>.</summary>
    public static IReadOnlySet<string> GetAuditIgnoredProperties(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return IgnoredCache.GetOrAdd(type, static t => Collect(t, IsAuditIgnored));
    }

    /// <summary>Names of public instance properties marked <see cref="MoneyAttribute"/>.</summary>
    public static IReadOnlySet<string> GetMoneyProperties(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return MoneyCache.GetOrAdd(type, static t => Collect(t, IsMoney));
    }

    private static HashSet<string> Collect(Type type, Func<PropertyInfo, bool> predicate) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(predicate)
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);
}
