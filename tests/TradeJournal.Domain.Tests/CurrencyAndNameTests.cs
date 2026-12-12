using TradeJournal.Domain.Common;
using TradeJournal.Domain.Portfolios;

namespace TradeJournal.Domain.Tests;

/// <summary>Plan task 1: currency and portfolio name value objects (acceptance criterion 2).</summary>
public sealed class CurrencyAndNameTests
{
    [Theory]
    [InlineData("USD", 2)]
    [InlineData("EUR", 2)]
    [InlineData("JPY", 0)]
    [InlineData("SGD", 2)]
    public void Known_codes_resolve_with_their_minor_units(string code, int minorUnits)
    {
        var currency = Currency.FromCode(code);

        currency.Code.Should().Be(code);
        currency.MinorUnits.Should().Be(minorUnits);
    }

    [Theory]
    [InlineData("usd")]
    [InlineData(" Usd ")]
    public void Lowercase_and_padded_input_is_normalized(string code) =>
        Currency.FromCode(code).Code.Should().Be("USD");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("US")]
    [InlineData("USDX")]
    [InlineData("XYZ")]
    [InlineData("BTC")]
    public void Unknown_or_malformed_codes_are_refused(string? code)
    {
        var act = () => Currency.FromCode(code);

        act.Should().Throw<DomainException>();
        Currency.TryFromCode(code, out _).Should().BeFalse();
    }

    [Fact]
    public void The_supported_list_is_the_fixed_ten()
    {
        Currency.Supported.Select(c => c.Code).Should().Equal("USD", "EUR", "GBP", "INR", "CAD", "AUD", "JPY", "CHF", "HKD", "SGD");
        Currency.Default.Code.Should().Be("USD");
    }

    [Theory]
    [InlineData("USD", "10", true)]
    [InlineData("USD", "10.5", true)]
    [InlineData("USD", "10.25", true)]
    [InlineData("USD", "10.250", true)]
    [InlineData("USD", "10.255", false)]
    [InlineData("JPY", "100", true)]
    [InlineData("JPY", "100.00", true)]
    [InlineData("JPY", "100.5", false)]
    public void Decimal_places_follow_the_currency(string code, string amount, bool allowed) =>
        Currency.FromCode(code).AllowsDecimalPlacesOf(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(allowed);

    [Theory]
    [InlineData("Main", "Main")]
    [InlineData("  Swing account  ", "Swing account")]
    public void Names_are_trimmed(string input, string expected) =>
        PortfolioName.Create(input).Value.Should().Be(expected);

    [Fact]
    public void A_name_of_exactly_100_characters_is_accepted() =>
        PortfolioName.Create(new string('a', 100)).Value.Should().HaveLength(100);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_names_are_refused(string? input)
    {
        var act = () => PortfolioName.Create(input);

        act.Should().Throw<DomainException>().WithMessage("*required*");
    }

    [Fact]
    public void Names_over_100_characters_are_refused()
    {
        var act = () => PortfolioName.Create(new string('a', 101));

        act.Should().Throw<DomainException>().WithMessage("*100 characters*");
    }
}
