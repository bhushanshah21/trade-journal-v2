using System.Text.Json;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Tests.Support;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;

namespace TradeJournal.Application.Tests;

/// <summary>A fake audited entity with dollar amounts, used to test redaction before real money fields exist.</summary>
public sealed class FakeTrade : IAuditable, IOwnedByUser
{
    public Guid OwnerUserId { get; set; }

    public string Symbol { get; set; } = string.Empty;

    [Money]
    public decimal PnL { get; set; }

    [Money]
    public decimal? Fees { get; set; }

    public decimal PnLPercent { get; set; }
}

/// <summary>Acceptance criterion 13: [Money] fields are null in audit DTOs when the owner hides dollar amounts.</summary>
public sealed class AuditRedactionTests
{
    private static readonly Guid Owner = Guid.NewGuid();

    [Fact]
    public async Task Money_fields_are_null_when_the_owner_hides_dollar_amounts()
    {
        var harness = Harness(ownerHides: true);

        var page = await harness.Dispatcher.Send(new GetAuditEntriesQuery(new AuditEntryFilter()));
        var single = await harness.Dispatcher.Send(new GetAuditEntryQuery(0));

        foreach (var dto in new[] { page.Items.Single(), single! })
        {
            dto.MoneyRedacted.Should().BeTrue();
            foreach (var json in new[] { dto.BeforeJson!, dto.AfterJson! })
            {
                using var doc = JsonDocument.Parse(json);
                doc.RootElement.GetProperty("PnL").ValueKind.Should().Be(JsonValueKind.Null);
                doc.RootElement.GetProperty("Fees").ValueKind.Should().Be(JsonValueKind.Null);
                doc.RootElement.GetProperty("PnLPercent").GetDecimal().Should().NotBe(0, "percentages still show");
                doc.RootElement.GetProperty("Symbol").GetString().Should().Be("AAPL");
            }

            dto.AfterJson.Should().NotContain("1500.25").And.NotContain("4.95");
        }
    }

    [Fact]
    public async Task Money_fields_show_when_the_owner_does_not_hide_them()
    {
        var harness = Harness(ownerHides: false);

        var dto = (await harness.Dispatcher.Send(new GetAuditEntriesQuery(new AuditEntryFilter()))).Items.Single();

        dto.MoneyRedacted.Should().BeFalse();
        dto.AfterJson.Should().Contain("1500.25").And.Contain("4.95");
        dto.BeforeJson.Should().Contain("1000.5");
    }

    [Fact]
    public async Task Entities_without_money_fields_are_never_changed()
    {
        var harness = Harness(ownerHides: true, entityType: "UserPreferences");

        var dto = (await harness.Dispatcher.Send(new GetAuditEntriesQuery(new AuditEntryFilter()))).Items.Single();

        dto.MoneyRedacted.Should().BeFalse();
        dto.AfterJson.Should().Contain("1500.25");
    }

    [Fact]
    public void Redact_handles_null_and_non_object_json()
    {
        var money = new HashSet<string> { "PnL" };
        AuditRedactor.Redact(null, money).Should().BeNull();
        AuditRedactor.Redact("[1,2]", money).Should().Be("[1,2]");
        AuditRedactor.Redact("not json", money).Should().BeNull("unknown shapes are never leaked when hiding");
    }

    private static AppHarness Harness(bool ownerHides, string entityType = nameof(FakeTrade))
    {
        var harness = new AppHarness(FakeCurrentUser.Admin());
        harness.Preferences.Hide[Owner] = ownerHides;
        harness.Audit.Entries.Add(AuditEntry.Create(
            DateTimeOffset.UtcNow,
            AuditAction.Update,
            entityType,
            "1",
            Owner,
            "owner@example.com",
            """{"Symbol":"AAPL","PnL":1000.5,"Fees":1.00,"PnLPercent":2.5}""",
            """{"Symbol":"AAPL","PnL":1500.25,"Fees":4.95,"PnLPercent":3.75}""",
            Owner,
            "c",
            null));
        return harness;
    }
}
