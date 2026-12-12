namespace TradeJournal.E2E;

/// <summary>QA: a revoked admin or a locked user must lose access on their next page load.</summary>
[Collection(AppCollection.Name)]
public sealed class QaRoleRevocationTests(AppFixture app)
{
    [Fact]
    public async Task A_demoted_admin_gets_403_on_the_next_admin_page_load()
    {
        var email = Steps.NewEmail("demoted");
        var bob = await app.NewPageAsync();
        await Steps.RegisterAsync(bob, email);

        var admin = await app.NewPageAsync();
        await Steps.SignInSuccessfullyAsync(admin, app.AdminEmail, app.AdminPassword);
        await ClickRowButtonAsync(admin, email, "Make admin");

        // Bob signs in again so his cookie carries the Admin role.
        await Steps.SignOutAsync(bob);
        await Steps.SignInSuccessfullyAsync(bob, email, Steps.Password);
        (await bob.GotoAsync("/admin/users"))!.Status.Should().Be(200);

        await ClickRowButtonAsync(admin, email, "Remove admin");

        var response = await bob.GotoAsync("/admin/users");
        response!.Status.Should().Be(403, "the Admin role was removed and the security stamp changed");
    }

    [Fact]
    public async Task A_locked_user_is_signed_out_on_the_next_page_load()
    {
        var email = Steps.NewEmail("locked");
        var bob = await app.NewPageAsync();
        await Steps.RegisterAsync(bob, email);

        var admin = await app.NewPageAsync();
        await Steps.SignInSuccessfullyAsync(admin, app.AdminEmail, app.AdminPassword);
        await ClickRowButtonAsync(admin, email, "Lock");

        await bob.GotoAsync("/settings");
        bob.Url.Should().Contain("/account/login", "a locked account must not keep using its existing session");
    }

    private static async Task ClickRowButtonAsync(IPage admin, string email, string button)
    {
        await admin.GotoAsync("/admin/users");
        var row = admin.GetByTestId("users-table").Locator("tbody tr", new() { HasText = email });
        await row.GetByRole(AriaRole.Button, new() { Name = button, Exact = true }).ClickAsync();
        await Assertions.Expect(admin.Locator(".mud-snackbar")).ToBeVisibleAsync();
    }
}
