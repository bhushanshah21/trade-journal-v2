using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Settings;
using TradeJournal.Application.Tests.Support;

namespace TradeJournal.Application.Tests;

/// <summary>Acceptance criterion 7: the target count validator.</summary>
public sealed class TradeTargetCountTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(-3)]
    public async Task Out_of_range_values_are_refused_with_a_message_and_not_saved(int count)
    {
        var harness = new AppHarness(FakeCurrentUser.Admin());

        var error = await FluentActions.Awaiting(() => harness.Dispatcher.Send(new SetTradeTargetCountCommand(count)))
            .Should().ThrowAsync<RequestValidationException>();

        error.Which.Errors[nameof(SetTradeTargetCountCommand.Count)].Should().ContainSingle()
            .Which.Should().Be("The number of trade targets must be between 1 and 10.");
        harness.Settings.Values.Should().BeEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    public async Task Values_in_range_are_saved(int count)
    {
        var harness = new AppHarness(FakeCurrentUser.Admin());

        await harness.Dispatcher.Send(new SetTradeTargetCountCommand(count));

        (await harness.Dispatcher.Send(new GetTradeTargetCountQuery())).Should().Be(count);
    }

    [Fact]
    public async Task Default_is_three_when_nothing_is_stored()
    {
        var harness = new AppHarness(FakeCurrentUser.User());

        (await harness.Dispatcher.Send(new GetTradeTargetCountQuery())).Should().Be(3);
    }
}
