namespace TradeJournal.E2E;

/// <summary>QA (defect 6): an anonymous caller's wrong passwords lock the sign-in form, not a signed-in user's session.</summary>
[Collection(AppCollection.Name)]
public sealed class QaLockoutFlowTests(AppFixture app)
{
    [Fact]
    public async Task Wrong_passwords_from_another_browser_do_not_end_a_signed_in_users_session()
    {
        var email = Steps.NewEmail("lockout");
        var bob = await app.NewPageAsync();
        await Steps.RegisterAsync(bob, email);

        var attacker = await app.NewPageAsync();
        for (var i = 0; i < 5; i++)
        {
            await Steps.SignInAsync(attacker, email, "Wrong-Passw0rd!");
            await Assertions.Expect(attacker.GetByTestId("login-error")).ToBeVisibleAsync();
        }

        // The sign-in form now refuses even the right password.
        await Steps.SignInAsync(attacker, email, Steps.Password);
        await Assertions.Expect(attacker.GetByTestId("login-error")).ToContainTextAsync("This account is locked.");

        // Bob's existing session keeps working: a fresh page load and a command.
        await bob.GotoAsync("/settings");
        bob.Url.Should().Contain("/settings");
        var toggle = bob.GetByLabel("Hide dollar amounts");
        await toggle.CheckAsync();
        await Assertions.Expect(bob.GetByText("Dollar amounts are now hidden.")).ToBeVisibleAsync();
        await bob.ReloadAsync();
        await Assertions.Expect(bob.GetByLabel("Hide dollar amounts")).ToBeCheckedAsync();
    }
}
