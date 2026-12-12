namespace TradeJournal.E2E;

/// <summary>Plan task 13: portfolios through a real browser (acceptance criteria 1, 5, 6, 7, 8, 10 and 15).</summary>
[Collection(AppCollection.Name)]
public sealed class PortfolioFlowTests(AppFixture app)
{
    [Fact]
    public async Task Create_edit_delete_and_restore_then_the_admin_sees_each_step_in_the_audit_trail()
    {
        var email = Steps.NewEmail("portfolio");
        var name = "Main " + Guid.NewGuid().ToString("N")[..6];
        var renamed = name + " renamed";
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, email);

        await page.GetByRole(AriaRole.Link, new() { Name = "Portfolios" }).ClickAsync();
        await page.WaitForURLAsync("**/portfolios");
        await Assertions.Expect(page.GetByTestId("portfolios-empty")).ToBeVisibleAsync();

        // 1: create.
        await PortfolioSteps.CreateAsync(page, name, "25000");
        var grid = page.GetByTestId("portfolios-grid");
        await Assertions.Expect(grid).ToContainTextAsync(name);
        await Assertions.Expect(grid).ToContainTextAsync("25,000.00");
        await Assertions.Expect(grid).ToContainTextAsync("USD");

        // 5: edit the name and the balance.
        await page.GetByTestId("edit-portfolio").ClickAsync();
        await PortfolioSteps.FillAsync(page, "portfolio-name", renamed);
        await PortfolioSteps.FillAsync(page, "portfolio-balance", "30000");
        await page.GetByTestId("save-portfolio").ClickAsync();
        await Assertions.Expect(grid).ToContainTextAsync(renamed);
        await Assertions.Expect(grid).ToContainTextAsync("30,000.00");

        // 7: delete after confirming.
        await page.GetByTestId("delete-portfolio").ClickAsync();
        await Assertions.Expect(page.GetByText($"Delete {renamed}? You can restore it from Show deleted.")).ToBeVisibleAsync();
        await page.Locator(".mud-dialog").GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();
        await Assertions.Expect(page.GetByTestId("portfolios-empty")).ToBeVisibleAsync();

        // 8: show deleted and restore.
        await page.GetByLabel("Show deleted").CheckAsync();
        await Assertions.Expect(page.GetByTestId("restore-portfolio")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByTestId("edit-portfolio")).ToHaveCountAsync(0);
        await page.GetByTestId("restore-portfolio").ClickAsync();
        await Assertions.Expect(page.GetByTestId("edit-portfolio")).ToBeVisibleAsync();
        await Steps.SignOutAsync(page);

        // The admin filters the audit trail to portfolios and sees the four steps by this user, newest first.
        await Steps.SignInSuccessfullyAsync(page, app.AdminEmail, app.AdminPassword);
        await page.GotoAsync("/admin/audit");
        await page.GetByTestId("filter-user").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasText = email }).ClickAsync();
        await page.GetByTestId("filter-entity").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasTextString = "Portfolio" }).ClickAsync();

        var rows = page.GetByTestId("audit-grid").Locator("tbody tr");
        await Assertions.Expect(rows).ToHaveCountAsync(4);
        var actions = (await rows.Locator("td:nth-child(3)").AllInnerTextsAsync()).Select(a => a.Trim());
        actions.Should().Equal("Restore", "Delete", "Update", "Create");
    }

    [Fact]
    public async Task Another_user_doesnt_see_someone_elses_portfolio()
    {
        var name = "Private " + Guid.NewGuid().ToString("N")[..6];
        var owner = await app.NewPageAsync();
        await Steps.RegisterAsync(owner, Steps.NewEmail("owner"));
        await owner.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(owner, name, "1000");
        await Assertions.Expect(owner.GetByTestId("portfolios-grid")).ToContainTextAsync(name);

        var other = await app.NewPageAsync();
        await Steps.RegisterAsync(other, Steps.NewEmail("other"));
        await other.GotoAsync("/portfolios");
        await Assertions.Expect(other.GetByTestId("portfolios-empty")).ToBeVisibleAsync();
        await other.GetByLabel("Show deleted").CheckAsync();
        await Assertions.Expect(other.GetByTestId("portfolios-empty")).ToBeVisibleAsync();
        (await other.ContentAsync()).Should().NotContain(name);
    }

    [Fact]
    public async Task With_hide_dollar_amounts_on_the_list_says_hidden_and_the_page_source_has_no_balance()
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("hidden"));
        await page.GotoAsync("/portfolios");
        await PortfolioSteps.CreateAsync(page, "Main", "25123.45");
        await Assertions.Expect(page.GetByTestId("portfolios-grid")).ToContainTextAsync("25,123.45");

        await page.GotoAsync("/settings");
        await page.GetByLabel("Hide dollar amounts").CheckAsync();
        await Assertions.Expect(page.GetByText("Dollar amounts are now hidden.")).ToBeVisibleAsync();

        await page.GotoAsync("/portfolios");
        await Assertions.Expect(page.GetByTestId("balance-hidden")).ToHaveTextAsync("Hidden");
        var html = await page.ContentAsync();
        html.Should().NotContain("25,123.45").And.NotContain("25123.45");

        // The edit dialog can't show or change the balance while it is hidden.
        await page.GetByTestId("edit-portfolio").ClickAsync();
        await Assertions.Expect(page.GetByText("Turn off Hide dollar amounts in Settings to change it.")).ToBeVisibleAsync();
        (await page.ContentAsync()).Should().NotContain("25123");
    }

    [Fact]
    public async Task Anonymous_visitors_opening_portfolios_are_sent_to_sign_in()
    {
        var page = await app.NewPageAsync();

        await page.GotoAsync("/portfolios");

        await page.WaitForURLAsync("**/account/login**");
        await Assertions.Expect(page.GetByTestId("login-form")).ToBeVisibleAsync();
    }
}

internal static class PortfolioSteps
{
    public static async Task CreateAsync(IPage page, string name, string balance)
    {
        var button = page.GetByTestId("new-portfolio-empty");
        if (await button.CountAsync() == 0)
        {
            button = page.GetByTestId("new-portfolio");
        }

        await button.ClickAsync();
        await FillAsync(page, "portfolio-name", name);
        await FillAsync(page, "portfolio-balance", balance);
        await page.GetByTestId("save-portfolio").ClickAsync();
        await Assertions.Expect(page.Locator(".mud-dialog")).ToHaveCountAsync(0);
    }

    /// <summary>MudBlazor text fields update on change, so leave the field after typing.</summary>
    public static async Task FillAsync(IPage page, string testId, string value)
    {
        var input = page.Locator($"input[data-testid={testId}], [data-testid={testId}] input").First;
        await input.FillAsync(value);
        await input.PressAsync("Tab");
    }
}
