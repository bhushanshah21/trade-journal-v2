using Bunit.TestDoubles;
using MudBlazor;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;
using TradeJournal.Web.Components.Pages.Admin;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests.Restyle;

/// <summary>ui-restyle task 13: the admin pages (criterion 10) and the audit action chips.</summary>
public sealed class AdminRestyleTests : WebTestContext
{
    public AdminRestyleTests()
        : base(Roles.Admin, Roles.User)
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("admin@example.com");
        auth.SetRoles(Roles.Admin, Roles.User);
    }

    [Fact]
    public void Each_admin_page_has_a_page_header()
    {
        foreach (var (cut, title) in new (IRenderedComponent<Microsoft.AspNetCore.Components.IComponent>, string)[]
        {
            (Render<AdminUsers>(), "Users"),
            (Render<AdminSettings>(), "App settings"),
            (Render<AdminAudit>(), "Audit trail"),
        })
        {
            cut.WaitForAssertion(() => cut.Find("[data-testid=page-header] h1").TextContent.Should().Be(title));
        }
    }

    [Theory]
    [InlineData(AuditAction.Create, "Create", "mud-chip-color-success")]
    [InlineData(AuditAction.Update, "Update", "mud-chip-color-primary")]
    [InlineData(AuditAction.Delete, "Delete", "mud-chip-color-error")]
    [InlineData(AuditAction.Login, "Login", "mud-chip-color-default")]
    [InlineData(AuditAction.LoginFailed, "LoginFailed", "mud-chip-color-warning")]
    public void Each_audit_action_has_its_chip(AuditAction action, string text, string colourClass)
    {
        var cut = Render<AuditActionChip>(p => p.Add(x => x.Action, action));

        cut.Find("[data-testid=audit-action]").TextContent.Trim().Should().Be(text);
        cut.Find(".mud-chip").ClassList.Should().Contain(colourClass);
    }
}
