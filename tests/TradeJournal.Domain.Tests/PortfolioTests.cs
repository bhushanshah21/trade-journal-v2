using System.Reflection;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;
using TradeJournal.Domain.Portfolios;

namespace TradeJournal.Domain.Tests;

/// <summary>Plan task 2: portfolio invariants (acceptance criteria 2, 7, 8 and 9 at the domain level).</summary>
public sealed class PortfolioTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Owner = Guid.NewGuid();

    private static Portfolio NewPortfolio(decimal balance = 25_000m, string currency = "USD") =>
        new(Owner, PortfolioName.Create("Main"), Currency.FromCode(currency), balance, T0);

    [Fact]
    public void A_new_portfolio_has_its_values_an_id_and_timestamps()
    {
        var p = NewPortfolio();

        p.Id.Should().NotBeEmpty();
        p.Id.Version.Should().Be(7);
        p.OwnerUserId.Should().Be(Owner);
        p.Name.Should().Be("Main");
        p.CurrencyCode.Should().Be("USD");
        p.StartingBalance.Should().Be(25_000m);
        p.CreatedAtUtc.Should().Be(T0);
        p.UpdatedAtUtc.Should().Be(T0);
        p.IsDeleted.Should().BeFalse();
        p.DeletedAtUtc.Should().BeNull();
        p.DeletedByUserId.Should().BeNull();
    }

    [Fact]
    public void An_owner_is_required()
    {
        var act = () => new Portfolio(Guid.Empty, PortfolioName.Create("Main"), Currency.Default, 1m, T0);

        act.Should().Throw<DomainException>();
    }

    [Theory]
    [InlineData("0", "USD")]
    [InlineData("-1", "USD")]
    [InlineData("1000000000.01", "USD")]
    [InlineData("100.123", "USD")]
    [InlineData("100.5", "JPY")]
    public void Invalid_starting_balances_are_refused(string balance, string currency)
    {
        var act = () => NewPortfolio(decimal.Parse(balance, System.Globalization.CultureInfo.InvariantCulture), currency);

        act.Should().Throw<DomainException>();
    }

    [Theory]
    [InlineData("0.01", "USD")]
    [InlineData("1000000000", "USD")]
    [InlineData("5000", "JPY")]
    public void Boundary_balances_are_accepted(string balance, string currency)
    {
        var act = () => NewPortfolio(decimal.Parse(balance, System.Globalization.CultureInfo.InvariantCulture), currency);

        act.Should().NotThrow();
    }

    [Fact]
    public void Changing_the_currency_rechecks_the_decimal_places_of_the_balance()
    {
        var p = NewPortfolio(100.50m);

        var act = () => p.ChangeCurrency(Currency.FromCode("JPY"), T0.AddHours(1));

        act.Should().Throw<DomainException>().WithMessage("JPY amounts can't have decimal places.");
        p.CurrencyCode.Should().Be("USD");
        p.UpdatedAtUtc.Should().Be(T0);
    }

    [Fact]
    public void Editing_checks_the_final_combination_of_currency_and_balance()
    {
        var p = NewPortfolio(100.50m);

        p.Edit(PortfolioName.Create("Main"), Currency.FromCode("JPY"), 100m, T0.AddHours(1)).Should().BeTrue();

        p.CurrencyCode.Should().Be("JPY");
        p.StartingBalance.Should().Be(100m);
    }

    [Fact]
    public void Edits_move_updated_at_only_when_something_changed()
    {
        var p = NewPortfolio();
        var t1 = T0.AddHours(1);

        p.Edit(PortfolioName.Create(" Main "), Currency.Default, null, t1).Should().BeFalse();
        p.UpdatedAtUtc.Should().Be(T0);

        p.Rename(PortfolioName.Create("Long term"), t1);
        p.Name.Should().Be("Long term");
        p.UpdatedAtUtc.Should().Be(t1);

        p.ChangeStartingBalance(30_000m, t1.AddHours(1));
        p.StartingBalance.Should().Be(30_000m);
        p.UpdatedAtUtc.Should().Be(t1.AddHours(1));
    }

    [Fact]
    public void A_null_balance_in_an_edit_keeps_the_stored_balance()
    {
        var p = NewPortfolio(12_345.67m);

        p.Edit(PortfolioName.Create("Renamed"), Currency.Default, null, T0.AddHours(1));

        p.StartingBalance.Should().Be(12_345.67m);
    }

    [Fact]
    public void Delete_sets_the_soft_delete_fields()
    {
        var p = NewPortfolio();
        var by = Guid.NewGuid();
        var t1 = T0.AddDays(1);

        p.Delete(by, t1);

        p.IsDeleted.Should().BeTrue();
        p.DeletedAtUtc.Should().Be(t1);
        p.DeletedByUserId.Should().Be(by);
    }

    [Fact]
    public void A_deleted_portfolio_cant_be_edited_or_deleted_again()
    {
        var p = NewPortfolio();
        p.Delete(Owner, T0.AddDays(1));

        ((Action)(() => p.Rename(PortfolioName.Create("Other"), T0.AddDays(2)))).Should().Throw<DomainException>();
        ((Action)(() => p.ChangeStartingBalance(1m, T0.AddDays(2)))).Should().Throw<DomainException>();
        ((Action)(() => p.Delete(Owner, T0.AddDays(2)))).Should().Throw<DomainException>();
    }

    [Fact]
    public void Restore_clears_the_soft_delete_fields_and_only_works_on_a_deleted_portfolio()
    {
        var p = NewPortfolio();
        ((Action)(() => p.Restore(T0.AddDays(1)))).Should().Throw<DomainException>();

        p.Delete(Owner, T0.AddDays(1));
        p.Restore(T0.AddDays(2));

        p.IsDeleted.Should().BeFalse();
        p.DeletedAtUtc.Should().BeNull();
        p.DeletedByUserId.Should().BeNull();
        p.UpdatedAtUtc.Should().Be(T0.AddDays(2));
    }

    [Fact]
    public void The_owner_has_no_public_setter()
    {
        var setter = typeof(Portfolio).GetProperty(nameof(Portfolio.OwnerUserId))!.GetSetMethod(nonPublic: false);

        setter.Should().BeNull();
        typeof(Portfolio).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Should().NotContain(m => m.Name.Contains("Owner", StringComparison.Ordinal) && m.Name.StartsWith("Set", StringComparison.Ordinal));
    }

    [Fact]
    public void The_starting_balance_is_money_and_the_version_is_not_audited()
    {
        AuditAttributes.GetMoneyProperties(typeof(Portfolio)).Should().BeEquivalentTo(nameof(Portfolio.StartingBalance));
        AuditAttributes.GetAuditIgnoredProperties(typeof(Portfolio)).Should().BeEquivalentTo(nameof(Portfolio.Version));
        typeof(IAuditable).IsAssignableFrom(typeof(Portfolio)).Should().BeTrue();
        typeof(IOwnedByUser).IsAssignableFrom(typeof(Portfolio)).Should().BeTrue();
        typeof(ISoftDeletable).IsAssignableFrom(typeof(Portfolio)).Should().BeTrue();
    }
}
