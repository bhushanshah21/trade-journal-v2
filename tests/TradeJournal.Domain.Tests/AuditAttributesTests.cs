using TradeJournal.Domain.Auditing;

namespace TradeJournal.Domain.Tests;

public sealed class AuditAttributesTests
{
    private sealed class Sample : IAuditable
    {
        public decimal Balance { get; set; }

        [Money]
        public decimal Amount { get; set; }

        [Money]
        public decimal? Fees { get; set; }

        [AuditIgnore]
        public string? Token { get; set; }

        public string Name { get; set; } = string.Empty;
    }

    private class BaseThing : IAuditable
    {
        [Money]
        public virtual decimal Price { get; set; }
    }

    private sealed class Derived : BaseThing
    {
        public override decimal Price { get; set; }
    }

    [Fact]
    public void Finds_money_properties() =>
        AuditAttributes.GetMoneyProperties(typeof(Sample)).Should().BeEquivalentTo("Amount", "Fees");

    [Fact]
    public void Finds_audit_ignored_properties() =>
        AuditAttributes.GetAuditIgnoredProperties(typeof(Sample)).Should().BeEquivalentTo("Token");

    [Fact]
    public void Types_without_attributes_have_none()
    {
        AuditAttributes.GetMoneyProperties(typeof(string)).Should().BeEmpty();
        AuditAttributes.GetAuditIgnoredProperties(typeof(Derived)).Should().BeEmpty();
        AuditAttributes.GetMoneyProperties(typeof(Derived)).Should().BeEquivalentTo("Price");
    }

    [Fact]
    public void Per_property_checks_match_the_attributes()
    {
        AuditAttributes.IsMoney(typeof(Sample).GetProperty(nameof(Sample.Amount))!).Should().BeTrue();
        AuditAttributes.IsMoney(typeof(Sample).GetProperty(nameof(Sample.Balance))!).Should().BeFalse();
        AuditAttributes.IsAuditIgnored(typeof(Sample).GetProperty(nameof(Sample.Token))!).Should().BeTrue();
    }
}
