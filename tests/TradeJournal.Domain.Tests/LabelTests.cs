using TradeJournal.Domain.Common;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>Journal plan task 1: label names, labels and <see cref="Trade.SetLabels"/> (criteria 1, 2, 3).</summary>
public sealed class LabelTests
{
    [Theory]
    [InlineData("Breakout", "Breakout", "BREAKOUT")]
    [InlineData("  breakout ", "breakout", "BREAKOUT")]
    [InlineData("Moved stop", "Moved stop", "MOVED STOP")]
    public void A_name_is_trimmed_and_normalized_ignoring_case(string input, string value, string normalized)
    {
        var name = LabelName.Create(input);

        name.Value.Should().Be(value);
        name.Normalized.Should().Be(normalized);
        LabelName.Normalize(input).Should().Be(normalized);
    }

    [Fact]
    public void Breakout_and_breakout_are_the_same_label_name() =>
        LabelName.Create("Breakout").Normalized.Should().Be(LabelName.Create("breakout ").Normalized);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_name_is_required(string? input)
    {
        LabelName.Check(input).Should().Be(LabelName.RequiredMessage);
        FluentActions.Invoking(() => LabelName.Create(input)).Should().Throw<DomainException>().WithMessage(LabelName.RequiredMessage);
    }

    [Fact]
    public void A_name_is_at_most_40_characters()
    {
        LabelName.Check(new string('a', 40)).Should().BeNull();
        LabelName.Check(" " + new string('a', 40) + " ").Should().BeNull("the name is trimmed first");
        LabelName.Check(new string('a', 41)).Should().Be(LabelName.TooLongMessage);
    }

    [Theory]
    [InlineData("Break\u0000out")]
    [InlineData("Break\nout")]
    [InlineData("Break\tout")]
    [InlineData("Break\u007Fout")]
    public void A_name_cant_contain_control_characters(string input) =>
        LabelName.Check(input).Should().Be(LabelName.ControlCharactersMessage);

    [Fact]
    public void A_label_keeps_its_owner_and_kind_and_can_be_renamed()
    {
        var label = new TradeLabel(Owner, LabelKind.Mistake, LabelName.Create("Moved stop"), T0);

        label.Id.Should().NotBeEmpty();
        label.OwnerUserId.Should().Be(Owner);
        label.Kind.Should().Be(LabelKind.Mistake);
        label.NormalizedName.Should().Be("MOVED STOP");

        label.Rename(LabelName.Create("Moved stop"), Now).Should().BeFalse();
        label.UpdatedAtUtc.Should().Be(T0);
        label.Rename(LabelName.Create("moved stop"), Now).Should().BeTrue("a change of case is a change");
        label.Rename(LabelName.Create("Chased entry"), Now).Should().BeTrue();
        label.Name.Should().Be("Chased entry");
        label.NormalizedName.Should().Be("CHASED ENTRY");
        label.UpdatedAtUtc.Should().Be(Now);
        label.Kind.Should().Be(LabelKind.Mistake);
    }

    [Fact]
    public void A_label_needs_an_owner_and_a_kind()
    {
        FluentActions.Invoking(() => new TradeLabel(Guid.Empty, LabelKind.Tag, LabelName.Create("x"), T0)).Should().Throw<DomainException>();
        FluentActions.Invoking(() => new TradeLabel(Owner, (LabelKind)9, LabelName.Create("x"), T0)).Should().Throw<DomainException>();
    }

    [Fact]
    public void Setting_labels_adds_links_for_the_trade_and_its_owner()
    {
        var trade = Long();
        var breakout = Tag("Breakout");
        var earnings = Tag("Earnings");
        var moved = new TradeLabel(Owner, LabelKind.Mistake, LabelName.Create("Moved stop"), T0);

        trade.SetLabels([breakout, earnings, moved], Now).Should().BeTrue();

        trade.LabelIds.Should().BeEquivalentTo([breakout.Id, earnings.Id, moved.Id]);
        trade.LabelLinks.Should().OnlyContain(l => l.TradeId == trade.Id && l.OwnerUserId == Owner && l.Id != Guid.Empty);
        trade.UpdatedAtUtc.Should().Be(Now, "every change to a trade's children moves its version");
    }

    [Fact]
    public void Setting_labels_only_adds_and_removes_what_changed()
    {
        var trade = Long();
        var a = Tag("A");
        var b = Tag("B");
        var c = Tag("C");
        trade.SetLabels([a, b], T0);
        var keptLink = trade.LabelLinks.Single(l => l.LabelId == a.Id);

        trade.SetLabels([b, a], Now).Should().BeFalse("the same set in another order is no change");
        trade.UpdatedAtUtc.Should().Be(T0);

        trade.SetLabels([a, c], Now).Should().BeTrue();

        trade.LabelIds.Should().BeEquivalentTo([a.Id, c.Id]);
        trade.LabelLinks.Single(l => l.LabelId == a.Id).Should().BeSameAs(keptLink, "an unchanged link is kept, not re-created");

        trade.SetLabels([], Now).Should().BeTrue();
        trade.LabelLinks.Should().BeEmpty();
    }

    [Fact]
    public void A_trade_can_have_up_to_20_labels()
    {
        var trade = Long();
        var twenty = Enumerable.Range(1, 20).Select(i => Tag($"Tag {i}")).ToList();

        trade.SetLabels(twenty, Now).Should().BeTrue();

        FluentActions.Invoking(() => trade.SetLabels([.. twenty, Tag("Tag 21")], Now))
            .Should().Throw<DomainException>().WithMessage(Trade.TooManyLabelsMessage);
        trade.LabelLinks.Should().HaveCount(20);
    }

    [Fact]
    public void A_label_can_only_be_on_a_trade_once()
    {
        var trade = Long();
        var a = Tag("A");

        FluentActions.Invoking(() => trade.SetLabels([a, a], Now)).Should().Throw<DomainException>().WithMessage(Trade.DuplicateLabelMessage);
        trade.LabelLinks.Should().BeEmpty();
    }

    [Fact]
    public void A_trade_cant_use_another_users_label()
    {
        var trade = Long();
        var theirs = new TradeLabel(Guid.NewGuid(), LabelKind.Tag, LabelName.Create("Breakout"), T0);

        FluentActions.Invoking(() => trade.SetLabels([theirs], Now)).Should().Throw<DomainException>().WithMessage(Trade.LabelOwnerMessage);
        trade.LabelLinks.Should().BeEmpty();
    }

    [Fact]
    public void A_deleted_trades_labels_cant_change()
    {
        var trade = Long();
        trade.Delete(Owner, T0);

        FluentActions.Invoking(() => trade.SetLabels([Tag("A")], Now)).Should().Throw<DomainException>();
    }

    private static TradeLabel Tag(string name) => new(Owner, LabelKind.Tag, LabelName.Create(name), T0);
}
