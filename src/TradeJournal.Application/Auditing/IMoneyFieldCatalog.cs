using System.Reflection;
using TradeJournal.Domain.Auditing;

namespace TradeJournal.Application.Auditing;

/// <summary>Knows which properties of an audited entity type hold dollar amounts.</summary>
public interface IMoneyFieldCatalog
{
    IReadOnlySet<string> GetMoneyProperties(string entityType);
}

/// <summary>
/// Finds <see cref="IAuditable"/> types in the given assemblies and their <see cref="MoneyAttribute"/> properties.
/// Entity types are matched by CLR type name, which is what the audit interceptor writes.
/// </summary>
public sealed class ReflectionMoneyFieldCatalog : IMoneyFieldCatalog
{
    private static readonly IReadOnlySet<string> Empty = new HashSet<string>();
    private readonly Dictionary<string, IReadOnlySet<string>> _byEntityType;

    public ReflectionMoneyFieldCatalog(IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        _byEntityType = assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IAuditable).IsAssignableFrom(t))
            .GroupBy(t => t.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => AuditAttributes.GetMoneyProperties(g.First()), StringComparer.Ordinal);
    }

    public IReadOnlySet<string> GetMoneyProperties(string entityType) =>
        _byEntityType.TryGetValue(entityType, out var props) ? props : Empty;
}
