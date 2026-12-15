using System.Globalization;
using TradeJournal.Domain.Common;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Tests;

/// <summary>Options plan task 1: option value objects, bounds and labels (acceptance criteria 4 and 9 at the domain level).</summary>
public sealed class OptionValueTests
{
    /// <summary>2026-12-15 12:00 in New York.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 17, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("1000000")]
    [InlineData("3.0000")]
    public void Contracts_accept_whole_numbers_in_range(string value) =>
        ContractQuantity.Check(Parse(value)).Should().BeNull();

    [Theory]
    [InlineData("1.5", "Contracts must be a whole number.")]
    [InlineData("0.5", "Contracts must be a whole number.")]
    [InlineData("0", "Contracts must be at least 1.")]
    [InlineData("-2", "Contracts must be at least 1.")]
    [InlineData("1000001", "Contracts can't be more than 1,000,000.")]
    public void Contracts_refuse_fractions_and_values_out_of_range(string value, string message)
    {
        ContractQuantity.Check(Parse(value)).Should().Be(message);
        var act = () => ContractQuantity.Create(Parse(value));
        act.Should().Throw<DomainException>().WithMessage(message);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    [InlineData(10_000)]
    public void Multiplier_accepts_1_to_10000(int value) => ContractMultiplier.Create(value).Value.Should().Be(value);

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    [InlineData(10_001)]
    public void Multiplier_refuses_values_out_of_range(int value)
    {
        var act = () => ContractMultiplier.Create(value);
        act.Should().Throw<DomainException>().WithMessage("Multiplier must be a whole number from 1 to 10,000.");
        ContractMultiplier.Default.Should().Be(100);
        ContractMultiplier.Stock.Should().Be(1);
    }

    [Theory]
    [InlineData("0", "Strike must be more than 0.")]
    [InlineData("10000000.0001", "Strike can't be more than 10,000,000.")]
    [InlineData("1.00001", "Strike can't have more than 4 decimal places.")]
    public void Strike_follows_the_price_rules(string value, string message)
    {
        var act = () => Strike.Create(Parse(value));
        act.Should().Throw<DomainException>().WithMessage(message);
        Strike.Create(200.5m).Value.Should().Be(200.5m);
    }

    [Fact]
    public void Expiration_runs_from_2000_to_10_years_after_today_in_new_york()
    {
        OptionExpiration.Check(new DateOnly(2000, 1, 1), Now).Should().BeNull();
        OptionExpiration.Check(new DateOnly(2020, 6, 19), Now).Should().BeNull("an old trade can be logged");
        OptionExpiration.Check(new DateOnly(2036, 12, 15), Now).Should().BeNull();
        OptionExpiration.Check(new DateOnly(1999, 12, 31), Now).Should().Be("Expiration can't be before 1 Jan 2000.");
        OptionExpiration.Check(new DateOnly(2036, 12, 16), Now).Should().Be("Expiration can't be more than 10 years from today.");

        var act = () => OptionExpiration.Create(new DateOnly(1999, 12, 31), Now);
        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Expiration_today_is_the_new_york_date_not_the_utc_date()
    {
        // 2026-12-16 03:00 UTC is still 2026-12-15 in New York, so 10 years ahead is 2036-12-15.
        var lateEvening = new DateTimeOffset(2026, 12, 16, 3, 0, 0, TimeSpan.Zero);
        OptionExpiration.LatestAllowed(lateEvening).Should().Be(new DateOnly(2036, 12, 15));
    }

    [Fact]
    public void Expiration_times_are_new_york_times_in_utc()
    {
        // January: New York is UTC-5.
        var winter = OptionExpiration.FromStored(new DateOnly(2027, 1, 15));
        winter.MarketCloseUtc.Should().Be(new DateTimeOffset(2027, 1, 15, 21, 0, 0, TimeSpan.Zero));
        winter.EndUtc.Should().Be(new DateTimeOffset(2027, 1, 16, 5, 0, 0, TimeSpan.Zero));
        winter.Text.Should().Be("15 Jan 2027");

        // July: New York is UTC-4.
        var summer = OptionExpiration.FromStored(new DateOnly(2027, 7, 16));
        summer.MarketCloseUtc.Should().Be(new DateTimeOffset(2027, 7, 16, 20, 0, 0, TimeSpan.Zero));
        summer.EndUtc.Should().Be(new DateTimeOffset(2027, 7, 17, 4, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("AAPL", OptionType.Call, "200", 2027, 1, 15, "AAPL 15 Jan 2027 200 C")]
    [InlineData("SPY", OptionType.Put, "500", 2027, 1, 15, "SPY 15 Jan 2027 500 P")]
    [InlineData("brk.b", OptionType.Put, "412.50", 2027, 3, 5, "BRK.B 5 Mar 2027 412.5 P")]
    public void The_contract_label_is_symbol_expiration_strike_and_type(string symbol, OptionType type, string strike, int y, int m, int d, string label)
    {
        var contract = new OptionContract(type, Strike.Create(Parse(strike)), OptionExpiration.FromStored(new DateOnly(y, m, d)), ContractMultiplier.Create(100));
        contract.Label(Symbol.Create(symbol)).Should().Be(label);
    }

    private static decimal Parse(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
