using System.Net;
using TradeJournal.Web.Tests.Support;

namespace TradeJournal.Web.Tests;

/// <summary>
/// QA for criteria 9 and 26 through the real app pipeline: anonymous visitors to the journal pages go to login, and every
/// spelling of a screenshot address answers 401 rather than a login redirect.
/// </summary>
public sealed class JournalAnonymousQaTests(EndpointFactory factory) : IClassFixture<EndpointFactory>
{
    [Theory]
    [InlineData("/journal")]
    [InlineData("/stats")]
    [InlineData("/journal/labels")]
    [InlineData("/stats?tag=0b7d8a1e-1a7e-4c55-9a43-3f1f6c4b8d01&dates=closed")]
    public async Task Anonymous_visitors_to_the_journal_pages_are_sent_to_login(string path)
    {
        using var client = factory.ClientFor(null);

        using var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.ToString().Should().Contain("/account/login");
    }

    [Theory]
    [InlineData("/trades/{0}/screenshots/{1}")]
    [InlineData("/TRADES/{0}/Screenshots/{1}")]
    [InlineData("/trades/{0}/screenshots/{1}/")]
    public async Task Anonymous_screenshot_requests_get_401_and_no_redirect(string pattern)
    {
        using var client = factory.ClientFor(null);

        using var response = await client.GetAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, pattern, Guid.NewGuid(), Guid.NewGuid()));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.Location.Should().BeNull();
        (await response.Content.ReadAsByteArrayAsync()).Should().BeEmpty();
    }
}
