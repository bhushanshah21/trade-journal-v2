using TradeJournal.Application.Auditing;
using TradeJournal.Domain.Auditing;

namespace TradeJournal.Application.Tests;

/// <summary>Plan task 12: the audit viewer's action filter lists Restore.</summary>
public sealed class AuditActionsTests
{
    [Fact]
    public void The_action_filter_lists_delete_and_restore() =>
        AuditActions.All.Should().Contain([AuditAction.Delete, AuditAction.Restore]);
}
