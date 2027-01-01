using TradeJournal.Application.Tests.Support;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Tests;

/// <summary>
/// Options plan task 6: option fields in the DTOs, hidden amounts, the instrument filter, form options and the preview
/// (criteria 2, 12, 14, 15, 16).
/// </summary>
public sealed class OptionQueryTests
{
    /// <summary>2026-12-14 10:00 in New York.</summary>
    private static readonly DateTimeOffset T0 = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly Expiry = new(2027, 1, 15);

    private readonly Guid _me = Guid.NewGuid();

    private (AppHarness App, Guid PortfolioId) Setup(bool hide = false)
    {
        var app = new AppHarness(FakeCurrentUser.User(_me));
        app.Preferences.Hide[_me] = hide;
        app.Clock.UtcNow = T0.AddDays(1);
        var portfolio = app.Portfolios.Seed(_me, "Main", 25_000m);
        return (app, portfolio.Id);
    }

    private Trade SeedCall(AppHarness app, Guid portfolioId, int buy = 2, DateOnly? expiration = null)
    {
        var contract = new OptionContract(OptionType.Call, Strike.Create(200m), OptionExpiration.FromStored(expiration ?? Expiry), ContractMultiplier.Create(100));
        var trade = new Trade(_me, portfolioId, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(5m), null, null, null, T0, InstrumentType.Option, contract);
        trade.SetInitialStop(Price.Create(3m), T0);
        trade.SetTargets([new TargetInput(1, Price.Create(8m), TargetPercent.Create(50m))], 3, T0);
        if (buy > 0)
        {
            trade.AddFill(FillSide.Buy, Quantity.Create(buy), Price.Create(5m), 1.3m, T0, T0);
        }

        return app.Trades.Seed(trade);
    }

    private Trade SeedStock(AppHarness app, Guid portfolioId)
    {
        var trade = new Trade(_me, portfolioId, Symbol.Create("MSFT"), TradeDirection.Long, null, Price.Create(100m), null, null, null, T0.AddMinutes(-5));
        return app.Trades.Seed(trade);
    }

    [Fact]
    public async Task Criterion_2_the_detail_has_the_contract_fields_and_multiplied_figures()
    {
        var (app, portfolioId) = Setup();
        var trade = SeedCall(app, portfolioId);

        var dto = await app.Dispatcher.Send(new GetMyTradeQuery(trade.Id));

        dto.Should().BeEquivalentTo(new
        {
            Instrument = InstrumentType.Option,
            IsOption = true,
            Symbol = "AAPL",
            ContractLabel = "AAPL 2027-01-15 200 C",
            DisplayName = "AAPL 2027-01-15 200 C",
            OptionType = (OptionType?)OptionType.Call,
            StrikePrice = (decimal?)200m,
            ExpirationDate = (DateOnly?)Expiry,
            Multiplier = 100,
            DaysToExpiration = (int?)31, // days left on the day after the entry (ui-fixes)
            DaysToExpirationAtEntry = (int?)32,
            PastExpiration = false,
            CanCloseAsExpired = false,
        });
        dto.Metrics.Should().BeEquivalentTo(new
        {
            OpenQuantity = (decimal?)2m,
            AverageEntry = (decimal?)5m,
            TotalEntryCost = (decimal?)1_000m,
            InitialRisk = (decimal?)400m,
            RiskPercent = (decimal?)1.6m,
            PositionSizePercent = (decimal?)4m,
            NotionalPercent = (decimal?)160m,
        });
        dto.Fills.Should().ContainSingle().Which.Reason.Should().Be(FillReason.Trade);
    }

    [Fact]
    public async Task A_stock_has_no_contract_fields()
    {
        var (app, portfolioId) = Setup();
        var trade = SeedStock(app, portfolioId);

        var dto = await app.Dispatcher.Send(new GetMyTradeQuery(trade.Id));
        var row = (await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter()))).Items.Single();

        dto.Should().BeEquivalentTo(new
        {
            Instrument = InstrumentType.Stock,
            ContractLabel = (string?)null,
            DisplayName = "MSFT",
            OptionType = (OptionType?)null,
            StrikePrice = (decimal?)null,
            ExpirationDate = (DateOnly?)null,
            Multiplier = 1,
            DaysToExpiration = (int?)null,
            PastExpiration = false,
        });
        dto.Metrics.NotionalPercent.Should().BeNull();
        row.Should().BeEquivalentTo(new { Instrument = InstrumentType.Stock, ContractLabel = (string?)null, DisplayName = "MSFT", Multiplier = 1 });
    }

    [Fact]
    public async Task Criterion_12_hidden_amounts_are_null_and_the_option_fields_still_show()
    {
        var (app, portfolioId) = Setup(hide: true);
        var trade = SeedCall(app, portfolioId);

        var dto = await app.Dispatcher.Send(new GetMyTradeQuery(trade.Id));
        var row = (await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter()))).Items.Single();

        foreach (var metrics in new[] { dto.Metrics, row.Metrics })
        {
            metrics.Should().BeEquivalentTo(new
            {
                OpenQuantity = (decimal?)null,
                TotalEntryCost = (decimal?)null,
                GrossPnl = (decimal?)null,
                NetPnl = (decimal?)null,
                TotalFees = (decimal?)null,
                InitialRisk = (decimal?)null,
                AverageEntry = (decimal?)5m,
                RiskPercent = (decimal?)1.6m,
                PositionSizePercent = (decimal?)4m,
                NotionalPercent = (decimal?)160m,
            });
        }

        dto.Fills.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Quantity = (decimal?)null, Fees = (decimal?)null, Price = 5m });
        dto.Should().BeEquivalentTo(new { StrikePrice = (decimal?)200m, ExpirationDate = (DateOnly?)Expiry, Multiplier = 100, DaysToExpiration = (int?)31, DaysToExpirationAtEntry = (int?)32 });
        dto.Targets.Should().ContainSingle().Which.Price.Should().Be(8m);
        dto.Stops.Should().ContainSingle().Which.Price.Should().Be(3m);
        row.Should().BeEquivalentTo(new { ContractLabel = "AAPL 2027-01-15 200 C", StrikePrice = (decimal?)200m, Multiplier = 100, DaysToExpiration = (int?)31 });
    }

    [Fact]
    public async Task Criterion_14_the_list_filters_by_instrument_and_flags_open_options_past_expiration()
    {
        var (app, portfolioId) = Setup();
        SeedStock(app, portfolioId);
        var open = SeedCall(app, portfolioId);
        var closed = SeedCall(app, portfolioId);
        closed.AddFill(FillSide.Sell, Quantity.Create(2), Price.Create(6m), 0m, T0.AddHours(1), T0.AddHours(1));
        app.Clock.UtcNow = new DateTimeOffset(2027, 1, 16, 15, 0, 0, TimeSpan.Zero);

        var options = (await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter(Instrument: InstrumentType.Option)))).Items;
        var stocks = (await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter(Instrument: InstrumentType.Stock)))).Items;
        var all = (await app.Dispatcher.Send(new ListMyTradesQuery(new JournalFilter()))).Items;

        options.Should().HaveCount(2).And.OnlyContain(r => r.Instrument == InstrumentType.Option && r.ContractLabel == "AAPL 2027-01-15 200 C");
        options.Single(r => r.Id == open.Id).PastExpiration.Should().BeTrue();
        options.Single(r => r.Id == closed.Id).PastExpiration.Should().BeFalse();
        stocks.Should().ContainSingle().Which.Symbol.Should().Be("MSFT");
        all.Should().HaveCount(3);

        (await app.Dispatcher.Send(new GetMyTradeQuery(open.Id))).Should().BeEquivalentTo(new { PastExpiration = true, CanCloseAsExpired = true });
    }

    [Fact]
    public async Task Close_as_expired_is_offered_from_the_expiration_date_in_new_york()
    {
        var (app, portfolioId) = Setup();
        var trade = SeedCall(app, portfolioId);

        app.Clock.UtcNow = new DateTimeOffset(2027, 1, 15, 4, 59, 0, TimeSpan.Zero);
        (await app.Dispatcher.Send(new GetMyTradeQuery(trade.Id))).CanCloseAsExpired.Should().BeFalse("it's still 14 Jan in New York");

        app.Clock.UtcNow = new DateTimeOffset(2027, 1, 15, 5, 0, 0, TimeSpan.Zero);
        var dto = await app.Dispatcher.Send(new GetMyTradeQuery(trade.Id));
        dto.CanCloseAsExpired.Should().BeTrue();
        dto.PastExpiration.Should().BeFalse("the expiration date itself isn't past it");
    }

    [Fact]
    public async Task Criterion_16_the_form_options_give_the_default_multiplier_and_the_preview_gives_percentages_for_an_option()
    {
        var (app, portfolioId) = Setup(hide: true);

        var options = await app.Dispatcher.Send(new GetTradeFormOptionsQuery());
        options.DefaultMultiplier.Should().Be(100);

        var preview = await app.Dispatcher.Send(new PreviewTradeQuery(
            portfolioId, 5m, 3m, [new(1, 8m, 50m), new(2, 10m, 50m)], 2m, 5m, InstrumentType.Option, 200m, null));

        preview.Should().BeEquivalentTo(new { RiskPercent = (decimal?)1.6m, PositionSizePercent = (decimal?)4m, NotionalPercent = (decimal?)160m });
        preview.Targets.Select(t => t.PlannedR).Should().Equal(1.5m, 2.5m);
    }

    [Fact]
    public async Task The_preview_ignores_fractional_contracts_and_a_bad_strike_or_multiplier()
    {
        var (app, portfolioId) = Setup();

        var fractional = await app.Dispatcher.Send(new PreviewTradeQuery(portfolioId, 5m, 3m, [], 1.5m, 5m, InstrumentType.Option, 200m, 100));
        fractional.Should().BeEquivalentTo(new { RiskPercent = (decimal?)null, PositionSizePercent = (decimal?)null, NotionalPercent = (decimal?)null });

        var badStrike = await app.Dispatcher.Send(new PreviewTradeQuery(portfolioId, 5m, 3m, [], 2m, 5m, InstrumentType.Option, -1m, 0));
        badStrike.Should().BeEquivalentTo(new { PositionSizePercent = (decimal?)4m, NotionalPercent = (decimal?)null }, "a bad multiplier falls back to 100");

        var stock = await app.Dispatcher.Send(new PreviewTradeQuery(portfolioId, 100m, 95m, [], 100m, 100m, InstrumentType.Stock, 200m, 100));
        stock.Should().BeEquivalentTo(new { PositionSizePercent = (decimal?)40m, NotionalPercent = (decimal?)null }, "a stock ignores the contract fields");
    }
}
