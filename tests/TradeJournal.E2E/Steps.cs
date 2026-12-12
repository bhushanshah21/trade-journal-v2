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
        await Assertions.Expect(page.GetByTestId("current-user")).ToHaveTextAsync(email);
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
        await Assertions.Expect(page.GetByTestId("current-user")).ToHaveTextAsync(email);
    }

    public static async Task SignOutAsync(IPage page)
    {
        await page.GetByTestId("logout").ClickAsync();
        await Assertions.Expect(page.GetByTestId("logged-out")).ToBeVisibleAsync();
    }

    public static Regex HomeUrl() => HomeRegex();

    [GeneratedRegex(@"^https?://[^/]+/?$")]
    private static partial Regex HomeRegex();
}
