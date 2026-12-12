namespace TradeJournal.Application.Abstractions;

/// <summary>The actor of the current operation (HTTP request or Blazor circuit).</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    Guid? UserId { get; }

    string? UserName { get; }

    IReadOnlyCollection<string> Roles { get; }

    /// <summary>Correlation id of the current HTTP request or circuit.</summary>
    string CorrelationId { get; }

    string? IpAddress { get; }

    bool IsInRole(string role);
}
