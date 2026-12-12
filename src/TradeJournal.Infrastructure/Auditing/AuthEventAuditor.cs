using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Abstractions;
using TradeJournal.Domain.Auditing;
using TradeJournal.Infrastructure.Persistence;

namespace TradeJournal.Infrastructure.Auditing;

/// <summary>Writes Login, Logout and LoginFailed rows. Never records a password.</summary>
public interface IAuthEventAuditor
{
    Task RecordAsync(AuditAction action, Guid? userId, string? userName, string? reason, CancellationToken cancellationToken = default);
}

internal sealed class AuthEventAuditor(
    IDbContextFactory<AppDbContext> contextFactory,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IAuthEventAuditor
{
    public const string EntityType = "Authentication";

    public async Task RecordAsync(AuditAction action, Guid? userId, string? userName, string? reason, CancellationToken cancellationToken = default)
    {
        if (action is not (AuditAction.Login or AuditAction.Logout or AuditAction.LoginFailed))
        {
            throw new ArgumentOutOfRangeException(nameof(action), action, "Only authentication events are recorded here.");
        }

        var details = new Dictionary<string, object?>(StringComparer.Ordinal) { ["Email"] = userName };
        if (reason is not null)
        {
            details["Reason"] = reason;
        }

        var entry = AuditEntry.Create(
            clock.UtcNow,
            action,
            EntityType,
            userId?.ToString(),
            userId,
            userName,
            beforeJson: null,
            afterJson: JsonSerializer.Serialize(details),
            ownerUserId: userId,
            currentUser.CorrelationId,
            currentUser.IpAddress);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.AuditEntries.Add(entry);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
