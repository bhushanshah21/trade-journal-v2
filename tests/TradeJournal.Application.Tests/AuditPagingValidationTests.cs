using TradeJournal.Application.Auditing;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Tests.Support;

namespace TradeJournal.Application.Tests;

/// <summary>QA defect 5: a page index whose offset overflows an int is a validation error, not a database error.</summary>
public sealed class AuditPagingValidationTests
{
    [Theory]
    [InlineData(int.MaxValue, 200)]
    [InlineData(int.MaxValue / 2, 3)]
    public async Task An_offset_past_int_max_is_refused_before_the_query_runs(int pageIndex, int pageSize)
    {
        var harness = new AppHarness(FakeCurrentUser.Admin());

        var error = await FluentActions.Awaiting(() => harness.Dispatcher.Send(new GetAuditEntriesQuery(new AuditEntryFilter(), pageIndex, pageSize)))
            .Should().ThrowAsync<RequestValidationException>();
        error.Which.Errors.Should().ContainKey(nameof(GetAuditEntriesQuery.PageIndex));
        harness.Audit.Calls.Should().Be(0);
    }

    [Fact]
    public async Task The_largest_offset_that_fits_is_allowed()
    {
        var harness = new AppHarness(FakeCurrentUser.Admin());

        var page = await harness.Dispatcher.Send(new GetAuditEntriesQuery(new AuditEntryFilter(), int.MaxValue / 200, 200));
        page.Items.Should().BeEmpty();
    }
}
