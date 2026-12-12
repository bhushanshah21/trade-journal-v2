using TradeJournal.Web.Components.Account;

namespace TradeJournal.Web.Tests;

public sealed class AccountEndpointsTests
{
    [Theory]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("/admin/audit", "/admin/audit")]
    [InlineData("/settings?x=1", "/settings?x=1")]
    [InlineData("https://evil.example.com", "/")]
    [InlineData("//evil.example.com", "/")]
    [InlineData("/\\evil.example.com", "/")]
    [InlineData("/account/logout", "/")]
    public void Return_urls_are_limited_to_local_app_paths(string? input, string expected) =>
        AccountEndpoints.SafeReturnUrl(input).Should().Be(expected);
}
