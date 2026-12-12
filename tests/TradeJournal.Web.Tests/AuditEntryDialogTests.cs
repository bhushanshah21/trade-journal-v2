using MudBlazor;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Admin;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>Acceptance criterion 13: the details dialog never renders dollar amounts the owner hides.</summary>
public sealed class AuditEntryDialogTests : WebTestContext
{
    private static readonly Guid Owner = Guid.NewGuid();

    public AuditEntryDialogTests()
        : base(Roles.Admin)
    {
        Audit.Entries.Add(AuditEntry.Create(
            DateTimeOffset.UtcNow,
            AuditAction.Update,
            nameof(FakePosition),
            "42",
            Owner,
            "owner@example.com",
            """{"Name":"acct","MarketValue":12345.67}""",
            """{"Name":"acct","MarketValue":98765.43}""",
            Owner,
            "corr-1",
            "10.0.0.5"));
    }

    [Fact]
    public async Task Hidden_amounts_are_not_rendered()
    {
        Preferences.Hide[Owner] = true;

        var provider = await ShowDialogAsync();

        provider.WaitForAssertion(() => provider.Find("[data-testid=after-json]").TextContent.Should().Contain("acct"));
        provider.Markup.Should().NotContain("98765.43").And.NotContain("12345.67");
        provider.Find("[data-testid=after-json]").TextContent.Should().Contain("null");
        provider.FindAll("[data-testid=money-redacted]").Should().ContainSingle();
    }

    [Fact]
    public async Task Amounts_are_rendered_when_the_owner_does_not_hide_them()
    {
        Preferences.Hide[Owner] = false;

        var provider = await ShowDialogAsync();

        provider.WaitForAssertion(() => provider.Find("[data-testid=after-json]").TextContent.Should().Contain("98765.43"));
        provider.Find("[data-testid=before-json]").TextContent.Should().Contain("12345.67");
        provider.FindAll("[data-testid=money-redacted]").Should().BeEmpty();
        provider.Find("[data-testid=audit-meta]").TextContent.Should().Contain("corr-1").And.Contain("10.0.0.5");
    }

    private async Task<IRenderedComponent<MudDialogProvider>> ShowDialogAsync()
    {
        var provider = Render<MudDialogProvider>();
        var dialogs = Services.GetRequiredService<IDialogService>();
        var parameters = new DialogParameters<AuditEntryDialog> { { d => d.EntryId, 42L } };
        await provider.InvokeAsync(() => dialogs.ShowAsync<AuditEntryDialog>("Audit entry", parameters));
        return provider;
    }
}
