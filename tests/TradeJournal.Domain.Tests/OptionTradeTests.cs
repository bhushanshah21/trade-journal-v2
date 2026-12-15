using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;
using TradeJournal.Domain.Trades;
using static TradeJournal.Domain.Tests.TradeBuilder;

namespace TradeJournal.Domain.Tests;

/// <summary>Options plan task 2: contract fields on the trade, construction rules and contract edits (criteria 1, 8, 9).</summary>
public sealed class OptionTradeTests
{
    [Fact]
    public void Criterion_1_a_new_option_trade_is_planned_with_its_contract()
    {
        var t = LongCall(plannedEntry: 5m);

        t.Instrument.Should().Be(InstrumentType.Option);
        t.IsOption.Should().BeTrue();
        t.Status.Should().Be(TradeStatus.Planned);
        t.Symbol.Should().Be("AAPL");
        t.OptionType.Should().Be(OptionType.Call);
        t.StrikePrice.Should().Be(200m);
        t.ExpirationDate.Should().Be(new DateOnly(2027, 1, 15));
        t.Multiplier.Should().Be(100);
        t.Contract.Should().Be(Contract(OptionType.Call, 200m));
        t.DisplayName.Should().Be("AAPL 15 Jan 2027 200 C");
    }

    [Fact]
    public void A_stock_trade_has_multiplier_1_and_no_contract()
    {
        var t = Long();

        t.Instrument.Should().Be(InstrumentType.Stock);
        t.IsOption.Should().BeFalse();
        t.Multiplier.Should().Be(1);
        t.OptionType.Should().BeNull();
        t.StrikePrice.Should().BeNull();
        t.ExpirationDate.Should().BeNull();
        t.Contract.Should().BeNull();
        t.DisplayName.Should().Be("AAPL");
    }

    [Fact]
    public void Criterion_9_an_option_needs_a_contract_and_a_stock_cant_have_one()
    {
        var optionWithout = () => new Trade(Owner, PortfolioId, Symbol.Create("AAPL"), TradeDirection.Long, null, null, null, null, null, T0, InstrumentType.Option);
        var stockWith = () => new Trade(Owner, PortfolioId, Symbol.Create("AAPL"), TradeDirection.Long, null, null, null, null, null, T0,
            InstrumentType.Stock, Contract(OptionType.Call, 200m));
        var unknown = () => new Trade(Owner, PortfolioId, Symbol.Create("AAPL"), TradeDirection.Long, null, null, null, null, null, T0, (InstrumentType)7);

        optionWithout.Should().Throw<DomainException>().WithMessage("An option trade needs its contract*");
        stockWith.Should().Throw<DomainException>().WithMessage("A stock trade has no option contract.");
        unknown.Should().Throw<DomainException>();
    }

    [Fact]
    public void Criterion_8_the_contract_can_change_while_there_are_no_fills()
    {
        var t = LongCall();
        var changed = t.EditContract(Contract(OptionType.Call, 210m, new DateOnly(2027, 2, 19)), Now);

        changed.Should().BeTrue();
        t.StrikePrice.Should().Be(210m);
        t.ExpirationDate.Should().Be(new DateOnly(2027, 2, 19));
        t.OptionType.Should().Be(OptionType.Call);
        t.Multiplier.Should().Be(100);
        t.UpdatedAtUtc.Should().Be(Now);
        t.DisplayName.Should().Be("AAPL 19 Feb 2027 210 C");
    }

    [Fact]
    public void An_unchanged_contract_reports_no_change()
    {
        var t = LongCall();
        t.EditContract(Contract(OptionType.Call, 200m), Now).Should().BeFalse();
        t.UpdatedAtUtc.Should().Be(T0);
    }

    [Fact]
    public void Criterion_8_the_contract_is_locked_once_the_trade_has_fills()
    {
        var t = LongCall();
        t.Buy(2, 5m);

        var act = () => t.EditContract(Contract(OptionType.Put, 200m), Now);

        act.Should().Throw<DomainException>().WithMessage("The contract can't change once the trade has fills.");
        t.OptionType.Should().Be(OptionType.Call);
    }

    [Fact]
    public void A_stock_has_no_contract_to_edit_and_a_deleted_trade_cant_change()
    {
        var stock = () => Long().EditContract(Contract(OptionType.Call, 200m), Now);
        stock.Should().Throw<DomainException>().WithMessage("Only an option trade has a contract.");

        var t = LongCall();
        t.Delete(Owner, Now);
        var deleted = () => t.EditContract(Contract(OptionType.Call, 210m), Now);
        deleted.Should().Throw<DomainException>().WithMessage("A deleted trade can't be changed.");
    }

    [Fact]
    public void The_contract_fields_are_audited_and_not_money()
    {
        AuditAttributes.GetMoneyProperties(typeof(Trade)).Should().BeEmpty();
        AuditAttributes.GetAuditIgnoredProperties(typeof(Trade)).Should().BeEquivalentTo(nameof(Trade.Version));
    }
}
