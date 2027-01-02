using System.Text.RegularExpressions;

namespace TradeJournal.E2E;

/// <summary>Small page helpers shared by the flows.</summary>
public static partial class Steps
{
    public const string Password = "E2e-Passw0rd!";

    public static string NewEmail(string prefix) => $"{prefix}-{Guid.NewGuid():N}@e2e.test";

    public static async Task RegisterAsync(IPage page, string email, string password = Password)
    {
        await page.GotoAsync("/account/register");
        await page.Locator("#email").FillAsync(email);
        await page.Locator("#password").FillAsync(password);
        await page.Locator("#confirmPassword").FillAsync(password);
        await page.GetByTestId("register-submit").ClickAsync();
        await page.WaitForURLAsync(HomeUrl());
        await ExpectSignedInAsAsync(page, email);
    }

    public static async Task SignInAsync(IPage page, string email, string password)
    {
        await page.GotoAsync("/account/login");
        await page.Locator("#email").FillAsync(email);
        await page.Locator("#password").FillAsync(password);
        await page.GetByTestId("login-submit").ClickAsync();
    }

    public static async Task SignInSuccessfullyAsync(IPage page, string email, string password)
    {
        await SignInAsync(page, email, password);
        await page.WaitForURLAsync(HomeUrl());
        await ExpectSignedInAsAsync(page, email);
    }

    /// <summary>The signed-in email sits in the user menu (ui-restyle): open it, check, close it.</summary>
    public static async Task ExpectSignedInAsAsync(IPage page, string email)
    {
        await OpenUserMenuAsync(page);
        await Assertions.Expect(page.GetByTestId("current-user")).ToHaveTextAsync(email);
        await CloseUserMenuAsync(page);
    }

    /// <summary>
    /// Escape only closes the menu once its keyboard handler is listening, which can lag the first paint,
    /// so a second try clicks the activator again (or the overlay above it), which closes an open menu.
    /// </summary>
    public static async Task CloseUserMenuAsync(IPage page)
    {
        var current = page.GetByTestId("current-user");
        await page.Keyboard.PressAsync("Escape");
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                await Assertions.Expect(current).ToBeHiddenAsync(new() { Timeout = 2000 });
                return;
            }
            catch (PlaywrightAssertionException)
            {
                await page.GetByTestId("user-menu").Locator("button").First.ClickAsync(new() { Force = true });
            }
        }

        await Assertions.Expect(current).ToBeHiddenAsync();
    }

    public static Task OpenUserMenuAsync(IPage page) => page.GetByTestId("user-menu").Locator("button").First.ClickAsync();

    public static async Task SignOutAsync(IPage page)
    {
        await OpenUserMenuAsync(page);
        await page.GetByTestId("logout").ClickAsync();
        await Assertions.Expect(page.GetByTestId("logged-out")).ToBeVisibleAsync();
    }

    public static Regex HomeUrl() => HomeRegex();

    [GeneratedRegex(@"^https?://[^/]+/?$")]
    private static partial Regex HomeRegex();
}
