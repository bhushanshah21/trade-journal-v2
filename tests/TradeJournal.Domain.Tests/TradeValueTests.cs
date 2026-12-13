using TradeJournal.Domain.Common;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Tests;

/// <summary>Plan task 1: trade value objects (acceptance criteria 4 and 8 at the domain level).</summary>
public sealed class TradeValueTests
{
    [Theory]
    [InlineData(" aapl ", "AAPL")]
    [InlineData("brk.b", "BRK.B")]
    [InlineData("rds-a", "RDS-A")]
    [InlineData("ABCDEFGHIJKL", "ABCDEFGHIJKL")]
    public void A_symbol_is_trimmed_and_upper_cased(string input, string expected) =>
        Symbol.Create(input).Value.Should().Be(expected);

    [Theory]
    [InlineData(null, "Symbol is required.")]
    [InlineData("   ", "Symbol is required.")]
    [InlineData("ABCDEFGHIJKLM", "Symbol can't be longer than 12 characters.")]
    [InlineData("AA PL", "Symbol can only have letters, digits, '.' and '-'.")]
    [InlineData("AAPL$", "Symbol can only have letters, digits, '.' and '-'.")]
    public void A_bad_symbol_is_refused(string? input, string message)
    {
        Symbol.Check(input).Should().Be(message);
        var act = () => Symbol.Create(input);
        act.Should().Throw<DomainException>().WithMessage(message);
    }

    [Theory]
    [InlineData("0.0001")]
    [InlineData("1")]
    [InlineData("1000000000")]
    [InlineData("12.3456")]
    public void Quantity_accepts_values_in_range_with_up_to_4_decimals(string value) =>
        Quantity.Check(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).Should().BeNull();

    [Theory]
    [InlineData("0", "Quantity must be more than 0.")]
    [InlineData("-1", "Quantity must be more than 0.")]
    [InlineData("1000000000.0001", "Quantity can't be more than 1,000,000,000.")]
    [InlineData("1.00001", "Quantity can't have more than 4 decimal places.")]
    public void Quantity_refuses_values_out_of_range(string value, string message)
    {
        var act = () => Quantity.Create(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture));
        act.Should().Throw<DomainException>().WithMessage(message);
    }

    [Theory]
    [InlineData("0", "Price must be more than 0.")]
    [InlineData("-0.01", "Price must be more than 0.")]
    [InlineData("10000000.0001", "Price can't be more than 10,000,000.")]
    [InlineData("0.00001", "Price can't have more than 4 decimal places.")]
    public void Price_refuses_values_out_of_range(string value, string message)
    {
        var act = () => Price.Create(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture));
        act.Should().Throw<DomainException>().WithMessage(message);
    }

    [Fact]
    public void Price_accepts_sub_penny_and_the_maximum()
    {
        Price.Create(0.0001m).Value.Should().Be(0.0001m);
        Price.Create(10_000_000m).Value.Should().Be(10_000_000m);
    }

    [Theory]
    [InlineData("0", "Target % must be more than 0.")]
    [InlineData("100.01", "Target % can't be more than 100.")]
    [InlineData("33.333", "Target % can't have more than 2 decimal places.")]
    public void Target_percent_refuses_values_out_of_range(string value, string message) =>
        TargetPercent.Check(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(message);

    [Fact]
    public void Target_percent_accepts_0_01_to_100() =>
        new[] { 0.01m, 33.33m, 100m }.Select(TargetPercent.Check).Should().OnlyContain(m => m == null);

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-1)]
    public void Rating_must_be_1_to_5(int value)
    {
        var act = () => Rating.Create(value);
        act.Should().Throw<DomainException>().WithMessage("Rating must be between 1 and 5.");
    }

    [Fact]
    public void Fees_and_exit_percent_bounds()
    {
        Fees.Check(0m).Should().BeNull();
        Fees.Check(-0.01m).Should().Be("Fees can't be negative.");
        Fees.Check(1.00001m).Should().Be("Fees can't have more than 4 decimal places.");
        ExitPercent.Check(0.5m).Should().NotBeNull();
        ExitPercent.Check(100.01m).Should().NotBeNull();
        ExitPercent.Check(12.345m).Should().NotBeNull();
        ExitPercent.Check(1m).Should().BeNull();
        ExitPercent.Check(100m).Should().BeNull();
    }

    [Fact]
    public void Setup_and_notes_lengths()
    {
        TradeText.CheckSetup(new string('x', 100)).Should().BeNull();
        TradeText.CheckSetup(new string('x', 101)).Should().Be("Setup can't be longer than 100 characters.");
        TradeText.CheckNotes(new string('x', 4000)).Should().BeNull();
        TradeText.CheckNotes(new string('x', 4001)).Should().Be("Notes can't be longer than 4000 characters.");
        TradeText.Clean("  ").Should().BeNull();
        TradeText.Clean(" Breakout ").Should().Be("Breakout");
    }
}
