using System.Text.Json;
using System.Text.Json.Nodes;
using TradeJournal.Application.Preferences;
using TradeJournal.Domain.Auditing;

namespace TradeJournal.Application.Auditing;

/// <summary>Maps audit rows to DTOs, nulling [Money] properties for owners who hide dollar amounts.</summary>
public sealed class AuditRedactor(IMoneyFieldCatalog moneyFields, IUserPreferencesRepository preferences)
{
    public async Task<IReadOnlyList<AuditEntryDto>> ToDtosAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var ownersWithMoney = entries
            .Where(e => e.OwnerUserId is not null && moneyFields.GetMoneyProperties(e.EntityType).Count > 0)
            .Select(e => e.OwnerUserId!.Value)
            .Distinct()
            .ToArray();

        var hideByOwner = ownersWithMoney.Length == 0
            ? new Dictionary<Guid, bool>()
            : await preferences.GetHideDollarAmountsAsync(ownersWithMoney, cancellationToken).ConfigureAwait(false);

        return entries.Select(e => ToDto(e, hideByOwner)).ToList();
    }

    private AuditEntryDto ToDto(AuditEntry entry, IReadOnlyDictionary<Guid, bool> hideByOwner)
    {
        var moneyProps = moneyFields.GetMoneyProperties(entry.EntityType);
        var redact = moneyProps.Count > 0
            && entry.OwnerUserId is { } owner
            && hideByOwner.TryGetValue(owner, out var hide)
            && hide;

        return new AuditEntryDto(
            entry.Id,
            entry.OccurredAtUtc,
            entry.UserId,
            entry.UserName,
            entry.Action,
            entry.EntityType,
            entry.EntityKey,
            redact ? Redact(entry.BeforeJson, moneyProps) : entry.BeforeJson,
            redact ? Redact(entry.AfterJson, moneyProps) : entry.AfterJson,
            entry.OwnerUserId,
            entry.CorrelationId,
            entry.IpAddress,
            redact);
    }

    internal static string? Redact(string? json, IReadOnlySet<string> moneyProps)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return json;
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            // Unknown shape: never leak it when money must be hidden.
            return null;
        }

        if (node is not JsonObject obj)
        {
            return json;
        }

        foreach (var name in obj.Select(p => p.Key).ToList())
        {
            if (moneyProps.Contains(name))
            {
                obj[name] = null;
            }
        }

        return obj.ToJsonString();
    }
}
