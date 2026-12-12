using System.Security.Claims;
using TradeJournal.Application.Abstractions;

namespace TradeJournal.Infrastructure.Services;

/// <summary>
/// Scoped holder for the actor of the current operation. The web host fills it per HTTP request
/// (middleware) and per Blazor circuit (circuit handler); background work uses <see cref="SetSystem"/>.
/// </summary>
public sealed class CurrentUserContext : ICurrentUser
{
    public const string SystemUserName = "system";

    private IReadOnlyCollection<string> _roles = [];

    public bool IsAuthenticated { get; private set; }

    public Guid? UserId { get; private set; }

    public string? UserName { get; private set; }

    public IReadOnlyCollection<string> Roles => _roles;

    public string CorrelationId { get; private set; } = NewCorrelationId();

    public string? IpAddress { get; private set; }

    public bool IsSystem { get; private set; }

    public static string NewCorrelationId() => Guid.NewGuid().ToString("N");

    public bool IsInRole(string role) => _roles.Contains(role, StringComparer.Ordinal);

    public void Set(ClaimsPrincipal? principal, string? ipAddress, string? correlationId)
    {
        var identity = principal?.Identity;
        IsAuthenticated = identity?.IsAuthenticated == true;
        UserId = IsAuthenticated && Guid.TryParse(principal!.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
        UserName = IsAuthenticated ? identity!.Name ?? principal!.FindFirstValue(ClaimTypes.Email) : null;
        _roles = IsAuthenticated
            ? principal!.FindAll(ClaimTypes.Role).Select(c => c.Value).Distinct(StringComparer.Ordinal).ToArray()
            : [];
        IpAddress = ipAddress;
        IsSystem = false;
        if (!string.IsNullOrWhiteSpace(correlationId))
        {
            CorrelationId = correlationId;
        }
    }

    /// <summary>Marks the scope as running on behalf of the system (seeding, migrations).</summary>
    public void SetSystem(string? correlationId = null)
    {
        IsAuthenticated = false;
        UserId = null;
        UserName = SystemUserName;
        _roles = [];
        IpAddress = null;
        IsSystem = true;
        CorrelationId = correlationId ?? NewCorrelationId();
    }

    /// <summary>Copies another actor into this scope (used when work runs in a fresh DI scope).</summary>
    public void CopyFrom(ICurrentUser other)
    {
        ArgumentNullException.ThrowIfNull(other);
        IsAuthenticated = other.IsAuthenticated;
        UserId = other.UserId;
        UserName = other.UserName;
        _roles = other.Roles.ToArray();
        IpAddress = other.IpAddress;
        CorrelationId = other.CorrelationId;
        IsSystem = other is CurrentUserContext { IsSystem: true };
    }
}
