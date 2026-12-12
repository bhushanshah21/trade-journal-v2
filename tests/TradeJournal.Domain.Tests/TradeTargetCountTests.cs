using TradeJournal.Domain.Common;
using TradeJournal.Domain.Settings;

namespace TradeJournal.Domain.Tests;

public sealed class TradeTargetCountTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(10)]
    public void Accepts_values_from_one_to_ten(int value) =>
        TradeTargetCount.Create(value).Value.Should().Be(value);

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void Rejects_values_out_of_range(int value) =>
        FluentActions.Invoking(() => TradeTargetCount.Create(value))
            .Should().Throw<DomainException>().WithMessage("*between 1 and 10*");

    [Fact]
    public void Default_is_three() => TradeTargetCount.Default.Value.Should().Be(3);

    [Theory]
    [InlineData("5", 5)]
    [InlineData(null, 3)]
    [InlineData("", 3)]
    [InlineData("abc", 3)]
    [InlineData("0", 3)]
    [InlineData("11", 3)]
    public void Stored_values_fall_back_to_the_default_when_invalid(string? stored, int expected) =>
        TradeTargetCount.FromStoredValue(stored).Value.Should().Be(expected);

    [Fact]
    public void Round_trips_through_the_stored_value() =>
        TradeTargetCount.FromStoredValue(TradeTargetCount.Create(7).ToStoredValue()).Should().Be(TradeTargetCount.Create(7));
}
