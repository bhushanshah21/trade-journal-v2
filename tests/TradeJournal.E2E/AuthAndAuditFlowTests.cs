namespace TradeJournal.E2E;

/// <summary>Acceptance criteria 1, 3, 4, 8, 9 and 10 through a real browser.</summary>
[Collection(AppCollection.Name)]
public sealed class AuthAndAuditFlowTests(AppFixture app)
{
    [Fact]
    public async Task Register_sign_in_sign_out_and_failed_sign_in_show_up_in_the_admin_audit_viewer()
    {
        var email = Steps.NewEmail("flow");
        var page = await app.NewPageAsync();

        await Steps.RegisterAsync(page, email);
        await Steps.SignOutAsync(page);

        await Steps.SignInAsync(page, email, "Wrong-passw0rd!");
        await Assertions.Expect(page.GetByTestId("login-error")).ToContainTextAsync("Invalid email or password");

        await Steps.SignInSuccessfullyAsync(page, email, Steps.Password);
        await Steps.SignOutAsync(page);

        // The admin filters the audit trail by that user.
        await Steps.SignInSuccessfullyAsync(page, app.AdminEmail, app.AdminPassword);
        await page.GotoAsync("/admin/audit");
        var grid = page.GetByTestId("audit-grid");
        await Assertions.Expect(grid).ToContainTextAsync(email);

        await page.GetByTestId("filter-user").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasText = email }).ClickAsync();

        var rows = grid.Locator("tbody tr");
        await Assertions.Expect(rows).ToHaveCountAsync(7);
        var actions = (await rows.AllInnerTextsAsync()).Select(r => r.Split('\t', StringSplitOptions.TrimEntries)).ToList();
        actions.Should().OnlyContain(cells => cells.Contains(email));

        // Newest first, filtered by actor. The failed-attempt counter updates (bumped on the wrong password, reset
        // on the next sign-in) happen before anyone is signed in, so they have no actor and don't match this filter;
        // they are still audited against the account (QA defect 4).
        actions.Select(cells => cells[2]).Should().Equal(
            "Logout", "Login", "LoginFailed", "Logout", "Login", "RoleAdded", "Create");

        // The Create row's details show the account without any secret.
        await rows.Last.ClickAsync();
        var after = page.GetByTestId("after-json");
        await Assertions.Expect(after).ToContainTextAsync(email);
        var json = await after.InnerTextAsync();
        json.Should().NotContain("PasswordHash").And.NotContain("SecurityStamp").And.NotContain("ConcurrencyStamp");
    }

    [Fact]
    public async Task Admin_can_filter_the_audit_trail_by_action()
    {
        var page = await app.NewPageAsync();
        await Steps.SignInSuccessfullyAsync(page, app.AdminEmail, app.AdminPassword);
        await page.GotoAsync("/admin/audit");
        var grid = page.GetByTestId("audit-grid");
        await Assertions.Expect(grid.Locator("tbody tr").First).ToBeVisibleAsync();

        await page.GetByTestId("filter-action").ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new() { HasTextString = "Login" }).First.ClickAsync();

        // The grid reloads from the server; wait until it shows only Login rows.
        var actionCells = grid.Locator("tbody tr td:nth-child(3)");
        IReadOnlyList<string> actions = [];
        for (var attempt = 0; attempt < 50; attempt++)
        {
            actions = await actionCells.AllInnerTextsAsync();
            if (actions.Count > 0 && actions.All(a => a.Trim() == "Login"))
            {
                break;
            }

            await page.WaitForTimeoutAsync(200);
        }

        actions.Should().NotBeEmpty().And.OnlyContain(a => a.Trim() == "Login");
    }

    [Theory]
    [InlineData("/admin/users")]
    [InlineData("/admin/settings")]
    [InlineData("/admin/audit")]
    public async Task A_non_admin_gets_403_on_admin_pages(string path)
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("plain"));

        var response = await page.GotoAsync(path);

        response!.Status.Should().Be(403);
        await Assertions.Expect(page.GetByText("Access denied")).ToBeVisibleAsync();
        (await page.ContentAsync()).Should().NotContain("audit-grid").And.NotContain("users-table");
    }

    [Fact]
    public async Task Anonymous_visitors_are_sent_to_sign_in()
    {
        var page = await app.NewPageAsync();

        await page.GotoAsync("/admin/audit");

        page.Url.Should().Contain("/account/login");
        await Assertions.Expect(page.GetByTestId("login-form")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task A_user_can_hide_dollar_amounts_and_it_sticks()
    {
        var page = await app.NewPageAsync();
        await Steps.RegisterAsync(page, Steps.NewEmail("hide"));
        await page.GotoAsync("/settings");

        var toggle = page.GetByLabel("Hide dollar amounts");
        await Assertions.Expect(toggle).Not.ToBeCheckedAsync();
        await toggle.CheckAsync();
        await Assertions.Expect(page.GetByText("Dollar amounts are now hidden.")).ToBeVisibleAsync();

        await page.ReloadAsync();
        await Assertions.Expect(page.GetByLabel("Hide dollar amounts")).ToBeCheckedAsync();
    }

    [Fact]
    public async Task Admin_target_count_refuses_out_of_range_values_and_saves_valid_ones()
    {
        var page = await app.NewPageAsync();
        await Steps.SignInSuccessfullyAsync(page, app.AdminEmail, app.AdminPassword);
        await page.GotoAsync("/admin/settings");

        var input = page.Locator("input[data-testid=target-count], [data-testid=target-count] input").First;
        await input.FillAsync("11");
        await page.GetByTestId("save-target-count").ClickAsync();
        await Assertions.Expect(page.GetByTestId("target-count-error")).ToContainTextAsync("between 1 and 10");

        await input.FillAsync("5");
        await page.GetByTestId("save-target-count").ClickAsync();
        await Assertions.Expect(page.GetByText("Number of trade targets set to 5.")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByTestId("target-count-error")).ToHaveCountAsync(0);
    }
}
