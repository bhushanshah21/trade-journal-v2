using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Persistence;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>
/// Options plan task 9 against PostgreSQL: the audit trail of contract fields, fill reasons and Close as expired, hide-$
/// redaction, the instrument filter, ownership, concurrency and rollback (criteria 1, 5, 7, 8, 13, 14, 17, 18, 19).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OptionLifecycleTests(PostgresFixture fixture)
{
    private static readonly string[] TradeTypes = [nameof(Trade), nameof(TradeFill), nameof(TradeStop), nameof(TradeTarget)];

    /// <summary>The contract of criterion 1. Its fills are dated well before it expires.</summary>
    private static readonly OptionContractInput Call200 = new(OptionType.Call, 200m, new DateOnly(2027, 1, 15), 100);

    /// <summary>Monday 2026-12-07 10:00 in New York.</summary>
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    /// <summary>A put that expired on Friday 2026-12-11 (before the tests run), sold on 2026-12-07.</summary>
    private static readonly OptionContractInput ExpiredPut = new(OptionType.Put, 500m, new DateOnly(2026, 12, 11), 100);

    [Fact]
    public async Task Criterion_1_creating_an_option_audits_its_contract_fields()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));

        var id = await SendAsync(host, owner, LongCall(portfolioId), "corr-create");

        var rows = await TradeAuditAsync(host);
        rows.Should().OnlyContain(r => r.Action == AuditAction.Create && r.CorrelationId == "corr-create");
        using var trade = JsonDocument.Parse(rows.Single(r => r.EntityType == nameof(Trade)).AfterJson!);
        var root = trade.RootElement;
        root.GetProperty("Instrument").GetString().Should().Be("Option");
        root.GetProperty("OptionType").GetString().Should().Be("Call");
        root.GetProperty("StrikePrice").GetDecimal().Should().Be(200m);
        root.GetProperty("ExpirationDate").GetString().Should().Be("2027-01-15");
        root.GetProperty("Multiplier").GetInt32().Should().Be(100);
        root.GetProperty("Status").GetString().Should().Be("Planned");

        var dto = await SendAsync(host, owner, new GetMyTradeQuery(id));
        dto.ContractLabel.Should().Be("AAPL 15 Jan 2027 200 C");
        await using var raw = host.RawContext();
        (await raw.Trades.AsNoTracking().SingleAsync()).Should().BeEquivalentTo(new
        {
            Instrument = InstrumentType.Option,
            OptionType = (OptionType?)OptionType.Call,
            StrikePrice = (decimal?)200m,
            ExpirationDate = (DateOnly?)new DateOnly(2027, 1, 15),
            Multiplier = 100,
        });
    }

    [Fact]
    public async Task Criteria_2_and_3_buy_2_sell_1_and_close_the_rest_with_reasons_in_the_fill_rows()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, LongCall(portfolioId));

        await SendAsync(host, owner, new AddFillCommand(id, FillSide.Buy, 2m, null, 5m, 0m, T0, await VersionAsync(host, owner, id)));
        var open = await SendAsync(host, owner, new GetMyTradeQuery(id));
        open.Metrics.Should().BeEquivalentTo(new
        {
            OpenQuantity = (decimal?)2m,
            TotalEntryCost = (decimal?)1_000m,
            InitialRisk = (decimal?)400m,
            RiskPercent = (decimal?)1.6m,
            PositionSizePercent = (decimal?)4m,
            NotionalPercent = (decimal?)160m,
        });

        await SendAsync(host, owner, new AddFillCommand(id, FillSide.Sell, 1m, null, 8m, 0m, T0.AddMinutes(10), open.Version));
        await SendAsync(host, owner, new AddFillCommand(id, FillSide.Sell, null, 100m, 10m, 0m, T0.AddMinutes(20), await VersionAsync(host, owner, id), FillReason.Exercised), "corr-exercise");

        var closed = await SendAsync(host, owner, new GetMyTradeQuery(id));
        closed.Status.Should().Be(TradeStatus.Closed);
        closed.Metrics.Should().BeEquivalentTo(new { NetPnl = (decimal?)800m, PnlPercent = (decimal?)80m, AccountPercent = (decimal?)3.2m, RMultiple = (decimal?)2m });
        var fillRow = (await TradeAuditAsync(host)).Single(r => r.CorrelationId == "corr-exercise" && r.EntityType == nameof(TradeFill));
        fillRow.AfterJson.Compact().Should().Contain("\"Reason\":\"Exercised\"").And.Contain("\"Quantity\":1");
        (await TradeAuditAsync(host)).Where(r => r.EntityType == nameof(TradeFill) && r.CorrelationId != "corr-exercise")
            .Should().OnlyContain(r => r.AfterJson.Compact()!.Contains("\"Reason\":\"Trade\"", StringComparison.Ordinal));
        await using var raw = host.RawContext();
        (await raw.TradeFills.AsNoTracking().Select(f => f.Reason).ToListAsync()).Should().BeEquivalentTo([FillReason.Trade, FillReason.Trade, FillReason.Exercised]);
    }

    [Fact]
    public async Task Criterion_5_close_as_expired_writes_the_fill_create_and_trade_update_with_one_correlation_id()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, ShortPut(portfolioId));

        var fillId = await SendAsync(host, owner, new CloseAsExpiredCommand(id, await VersionAsync(host, owner, id)), "corr-expire");

        var rows = (await TradeAuditAsync(host)).Where(r => r.CorrelationId == "corr-expire").ToList();
        rows.Select(r => (r.EntityType, r.Action)).Should().BeEquivalentTo([(nameof(TradeFill), AuditAction.Create), (nameof(Trade), AuditAction.Update)]);
        rows.Single(r => r.EntityType == nameof(TradeFill)).AfterJson.Compact().Should()
            .Contain("\"Reason\":\"Expired\"").And.Contain("\"Price\":0").And.Contain("\"Side\":\"Buy\"").And.Contain("\"Quantity\":1");
        var update = rows.Single(r => r.EntityType == nameof(Trade));
        update.BeforeJson.Compact().Should().Contain("\"Status\":\"Open\"");
        update.AfterJson.Compact().Should().Contain("\"Status\":\"Closed\"").And.Contain("ClosedAtUtc").And.Contain("\"Style\":\"Swing\"");

        var dto = await SendAsync(host, owner, new GetMyTradeQuery(id));
        dto.Fills.Single(f => f.Id == fillId).Should().BeEquivalentTo(new
        {
            Price = 0m,
            Reason = FillReason.Expired,
            ExecutedAtUtc = new DateTimeOffset(2026, 12, 11, 21, 0, 0, TimeSpan.Zero),
        });
        dto.Metrics.Should().BeEquivalentTo(new { NetPnl = (decimal?)400m, RMultiple = (decimal?)1m });
    }

    [Fact]
    public async Task D1_criterion_8_close_as_expired_after_a_late_first_buy_audits_the_fill_at_that_time_and_the_trade_update()
    {
        // 2027-01-15 17:00 and 22:00 in New York (UTC-5).
        var lateBuy = new DateTimeOffset(2027, 1, 15, 22, 0, 0, TimeSpan.Zero);
        var clock = new FixedClock(new DateTimeOffset(2027, 1, 16, 3, 0, 0, TimeSpan.Zero));
        await using var host = await TestHost.CreateAsync(fixture, configure: s => s.TryAddSingleton<IDateTimeProvider>(clock));
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, LongCall(portfolioId, new FirstFillInput(1m, 5m, 0m, lateBuy)));

        var fillId = await SendAsync(host, owner, new CloseAsExpiredCommand(id, await VersionAsync(host, owner, id)), "corr-late-expire");

        var rows = (await TradeAuditAsync(host)).Where(r => r.CorrelationId == "corr-late-expire").ToList();
        rows.Select(r => (r.EntityType, r.Action)).Should().BeEquivalentTo([(nameof(TradeFill), AuditAction.Create), (nameof(Trade), AuditAction.Update)]);
        var fillRow = rows.Single(r => r.EntityType == nameof(TradeFill));
        fillRow.EntityKey.Should().Contain(fillId.ToString());
        using (var fill = JsonDocument.Parse(fillRow.AfterJson!))
        {
            fill.RootElement.GetProperty("ExecutedAtUtc").GetDateTimeOffset().Should().Be(lateBuy);
            fill.RootElement.GetProperty("Reason").GetString().Should().Be("Expired");
            fill.RootElement.GetProperty("Side").GetString().Should().Be("Sell");
            fill.RootElement.GetProperty("Price").GetDecimal().Should().Be(0m);
        }

        var update = rows.Single(r => r.EntityType == nameof(Trade));
        update.BeforeJson.Compact().Should().Contain("\"Status\":\"Open\"");
        update.AfterJson.Compact().Should().Contain("\"Status\":\"Closed\"");
        using (var trade = JsonDocument.Parse(update.AfterJson!))
        {
            trade.RootElement.GetProperty("ClosedAtUtc").GetDateTimeOffset().Should().Be(lateBuy);
        }

        await using var raw = host.RawContext();
        var stored = await raw.TradeFills.AsNoTracking().SingleAsync(f => f.Id == fillId);
        stored.ExecutedAtUtc.Should().Be(lateBuy);
        var dto = await SendAsync(host, owner, new GetMyTradeQuery(id));
        dto.Status.Should().Be(TradeStatus.Closed);
        dto.Metrics.NetPnl.Should().Be(-500m);
    }

    [Fact]
    public async Task Criterion_8_a_contract_change_audits_only_the_changed_fields_and_is_refused_once_there_are_fills()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, LongCall(portfolioId));

        await SendAsync(host, owner, new UpdateOptionContractCommand(id, Call200 with { Strike = 210m, ExpirationDate = new DateOnly(2027, 2, 19) }, await VersionAsync(host, owner, id)), "corr-contract");

        var update = (await TradeAuditAsync(host)).Single(r => r.CorrelationId == "corr-contract");
        update.EntityType.Should().Be(nameof(Trade));
        update.Action.Should().Be(AuditAction.Update);
        PropertyNames(update.AfterJson).Should().BeEquivalentTo("Id", "StrikePrice", "ExpirationDate", "UpdatedAtUtc");
        update.BeforeJson.Compact().Should().Contain("\"StrikePrice\":200").And.Contain("\"ExpirationDate\":\"2027-01-15\"");
        update.AfterJson.Compact().Should().Contain("\"StrikePrice\":210").And.Contain("\"ExpirationDate\":\"2027-02-19\"");

        await SendAsync(host, owner, new AddFillCommand(id, FillSide.Buy, 1m, null, 5m, 0m, T0, await VersionAsync(host, owner, id)));
        var auditCount = (await TradeAuditAsync(host)).Count;
        await FluentActions.Awaiting(async () => await SendAsync(host, owner, new UpdateOptionContractCommand(id, Call200, await VersionAsync(host, owner, id))))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.ContractLocked);
        (await TradeAuditAsync(host)).Should().HaveCount(auditCount);
    }

    [Fact]
    public async Task Criterion_13_the_admin_viewer_redacts_option_contracts_and_fees_but_shows_reason_and_contract_fields()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, LongCall(portfolioId, new FirstFillInput(4817m, 5m, 4.56m, T0)));
        await SendAsync(host, owner, new AddFillCommand(id, FillSide.Sell, 4817m, null, 12m, 7.89m, T0.AddHours(1), await VersionAsync(host, owner, id), FillReason.Exercised));
        await SendAsync(host, owner, new SetHideDollarAmountsCommand(true));

        var fills = (await SendAsync(host, admin, new GetAuditEntriesQuery(new AuditEntryFilter(EntityType: nameof(TradeFill))))).Items;
        fills.Should().HaveCount(2).And.OnlyContain(r => r.MoneyRedacted);
        foreach (var row in fills)
        {
            row.AfterJson.Compact().Should().Contain("\"Quantity\":null").And.Contain("\"Fees\":null").And.Contain("\"Reason\":")
                .And.NotContain("4817").And.NotContain("4.56").And.NotContain("7.89");
        }

        fills.Should().Contain(r => r.AfterJson.Compact()!.Contains("\"Reason\":\"Exercised\"", StringComparison.Ordinal));
        var tradeRows = (await SendAsync(host, admin, new GetAuditEntriesQuery(new AuditEntryFilter(EntityType: nameof(Trade))))).Items;
        tradeRows.Single(r => r.Action == AuditAction.Create).AfterJson.Compact().Should()
            .Contain("\"StrikePrice\":200").And.Contain("\"ExpirationDate\":\"2027-01-15\"").And.Contain("\"Multiplier\":100");
    }

    [Fact]
    public async Task Criterion_14_the_repository_filters_by_instrument_and_pages()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        await SendAsync(host, owner, new CreateTradeCommand(portfolioId, "MSFT", TradeDirection.Long, null, 100m, null, [], null, null, null, null));
        var calls = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            calls.Add(await SendAsync(host, owner, LongCall(portfolioId, new FirstFillInput(1m, 5m, 0m, T0.AddDays(i)))));
        }

        await using var scope = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User));
        var repo = scope.ServiceProvider.GetRequiredService<ITradeRepository>();

        var first = await repo.ListForOwnerAsync(owner.Id, new JournalFilter(Instrument: InstrumentType.Option), 0, 2, default);
        first.TotalCount.Should().Be(3);
        first.Items.Select(t => t.Id).Should().Equal(calls[2], calls[1]);
        first.Items.Should().OnlyContain(t => t.IsOption && t.Fills.Count == 1);
        (await repo.ListForOwnerAsync(owner.Id, new JournalFilter(Instrument: InstrumentType.Option), 1, 2, default)).Items.Select(t => t.Id).Should().Equal(calls[0]);
        (await repo.ListForOwnerAsync(owner.Id, new JournalFilter(Instrument: InstrumentType.Stock), 0, 10, default)).Items.Should().ContainSingle().Which.Symbol.Should().Be("MSFT");

        var rows = (await SendAsync(host, owner, new ListMyTradesQuery(new JournalFilter(Instrument: InstrumentType.Option)))).Items;
        rows.Should().HaveCount(3).And.OnlyContain(r => r.ContractLabel == "AAPL 15 Jan 2027 200 C");
    }

    [Fact]
    public async Task Criterion_17_another_user_or_an_admin_cant_reach_an_option_and_nothing_is_changed_or_audited()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var other = await host.CreateUserAsync("other@example.com", roles: Roles.User);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var planned = await SendAsync(host, owner, LongCall(portfolioId));
        var open = await SendAsync(host, owner, ShortPut(portfolioId));
        var deleted = await SendAsync(host, owner, LongCall(portfolioId));
        await SendAsync(host, owner, new DeleteTradeCommand(deleted, await VersionAsync(host, owner, deleted)));
        var plannedVersion = await VersionAsync(host, owner, planned);
        var openVersion = await VersionAsync(host, owner, open);
        var auditBefore = (await TradeAuditAsync(host)).Count;

        foreach (var intruder in new[] { other, admin })
        {
            var attempts = new Func<Task>[]
            {
                () => SendAsync(host, intruder, new GetMyTradeQuery(open)),
                () => SendAsync(host, intruder, new UpdateOptionContractCommand(planned, Call200 with { Strike = 1m }, plannedVersion)),
                () => SendAsync(host, intruder, new AddFillCommand(open, FillSide.Buy, 1m, null, 1m, 0m, T0.AddHours(1), openVersion)),
                () => SendAsync(host, intruder, new CloseAsExpiredCommand(open, openVersion)),
                () => SendAsync(host, intruder, new DeleteTradeCommand(open, openVersion)),
                () => SendAsync(host, intruder, new RestoreTradeCommand(deleted)),
            };
            foreach (var attempt in attempts)
            {
                await attempt.Should().ThrowAsync<NotFoundException>();
            }
        }

        (await TradeAuditAsync(host)).Should().HaveCount(auditBefore);
        (await VersionAsync(host, owner, planned)).Should().Be(plannedVersion);
        (await VersionAsync(host, owner, open)).Should().Be(openVersion);
    }

    [Fact]
    public async Task Criterion_18_two_tabs_changing_the_contract_or_closing_as_expired_the_second_is_refused()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var planned = await SendAsync(host, owner, LongCall(portfolioId));
        var open = await SendAsync(host, owner, ShortPut(portfolioId));

        var stalePlanned = await VersionAsync(host, owner, planned);
        await SendAsync(host, owner, new UpdateOptionContractCommand(planned, Call200 with { Strike = 205m }, stalePlanned));
        await FluentActions.Awaiting(() => SendAsync(host, owner, new UpdateOptionContractCommand(planned, Call200 with { Strike = 210m }, stalePlanned)))
            .Should().ThrowAsync<ConcurrencyException>().WithMessage(TradeMessages.ChangedElsewhere);

        var staleOpen = await VersionAsync(host, owner, open);
        await SendAsync(host, owner, new CloseAsExpiredCommand(open, staleOpen));
        await FluentActions.Awaiting(() => SendAsync(host, owner, new CloseAsExpiredCommand(open, staleOpen)))
            .Should().ThrowAsync<ConcurrencyException>().WithMessage(TradeMessages.ChangedElsewhere);

        await using var raw = host.RawContext();
        (await raw.Trades.AsNoTracking().SingleAsync(t => t.Id == planned)).StrikePrice.Should().Be(205m);
        (await raw.TradeFills.AsNoTracking().CountAsync(f => f.TradeId == open)).Should().Be(2);
    }

    [Fact]
    public async Task Criterion_18_the_row_version_catches_a_contract_change_and_an_expiry_racing_between_load_and_save()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, ShortPut(portfolioId));
        var now = DateTimeOffset.UtcNow;

        await using var first = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User));
        await using var second = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User));
        var repoOne = first.ServiceProvider.GetRequiredService<ITradeRepository>();
        var repoTwo = second.ServiceProvider.GetRequiredService<ITradeRepository>();
        var one = (await repoOne.GetForUpdateAsync(id, owner.Id, false, default))!;
        var two = (await repoTwo.GetForUpdateAsync(id, owner.Id, false, default))!;

        one.CloseAsExpired(now);
        await repoOne.SaveChangesAsync(default);
        two.AddFill(FillSide.Buy, Quantity.Create(1m), Price.Create(1m), 0m, T0.AddHours(1), now);
        var act = () => repoTwo.SaveChangesAsync(default);

        await act.Should().ThrowAsync<ConcurrencyException>();
        await using var raw = host.RawContext();
        (await raw.TradeFills.AsNoTracking().Where(f => f.TradeId == id).Select(f => f.Reason).ToListAsync())
            .Should().BeEquivalentTo([FillReason.Trade, FillReason.Expired]);
    }

    [Fact]
    public async Task Criterion_19_an_option_closed_on_a_later_new_york_date_becomes_swing_with_an_audit_update()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, LongCall(portfolioId, new FirstFillInput(1m, 5m, 0m, T0)));

        await SendAsync(host, owner, new AddFillCommand(id, FillSide.Sell, 1m, null, 6m, 0m, T0.AddDays(1), await VersionAsync(host, owner, id)), "corr-swing");

        (await SendAsync(host, owner, new GetMyTradeQuery(id))).Style.Should().Be(TradeStyle.Swing);
        var update = (await TradeAuditAsync(host)).Single(r => r.CorrelationId == "corr-swing" && r.EntityType == nameof(Trade));
        update.BeforeJson.Compact().Should().Contain("\"Style\":\"Day\"");
        update.AfterJson.Compact().Should().Contain("\"Style\":\"Swing\"").And.Contain("\"Status\":\"Closed\"");
    }

    [Fact]
    public async Task A_failure_later_in_the_same_save_rolls_back_an_option_its_expiry_fill_and_their_audit_rows()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));

        await using (var scope = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User)))
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var context = await factory.CreateDbContextAsync();
            var now = DateTimeOffset.UtcNow;
            var good = new Trade(owner.Id, portfolioId, Symbol.Create("SPY"), TradeDirection.Short, null, null, null, null, null, T0,
                InstrumentType.Option, ExpiredPut.ToContract(now));
            good.AddFill(FillSide.Sell, Quantity.Create(1m), Price.Create(4m), 0m, T0, now);
            good.CloseAsExpired(now);
            context.Trades.Add(good);
            context.Trades.Add(new Trade(owner.Id, Guid.NewGuid(), Symbol.Create("MSFT"), TradeDirection.Long, null, null, null, null, null, T0));

            var act = () => context.SaveChangesAsync();

            await act.Should().ThrowAsync<DbUpdateException>();
        }

        await using var raw = host.RawContext();
        (await raw.Trades.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        (await raw.TradeFills.CountAsync()).Should().Be(0);
        (await TradeAuditAsync(host)).Should().BeEmpty();
    }

    private static CreateTradeCommand LongCall(Guid portfolioId, FirstFillInput? fill = null) =>
        new(portfolioId, "AAPL", TradeDirection.Long, null, 5m, 3m, [new TargetRow(1, 8m, 50m), new TargetRow(2, 10m, 50m)], null, null, null, fill,
            InstrumentType.Option, Call200);

    private static CreateTradeCommand ShortPut(Guid portfolioId) =>
        new(portfolioId, "SPY", TradeDirection.Short, null, null, 8m, [], null, null, null, new FirstFillInput(1m, 4m, 0m, T0),
            InstrumentType.Option, ExpiredPut);

    private static async Task<uint> VersionAsync(TestHost host, AppUser user, Guid id) => (await SendAsync(host, user, new GetMyTradeQuery(id))).Version;

    private static Task<List<AuditEntry>> TradeAuditAsync(TestHost host) =>
        host.AuditRowsAsync(q => q.Where(e => TradeTypes.Contains(e.EntityType)).OrderBy(e => e.Id));

    private static async Task<T> SendAsync<T>(TestHost host, AppUser user, IRequest<T> request, string? correlationId = null)
    {
        var roles = user.Email!.StartsWith("admin", StringComparison.Ordinal) ? new[] { Roles.Admin, Roles.User } : [Roles.User];
        await using var scope = host.Scope(TestHost.Principal(user.Id, user.Email!, roles), correlationId: correlationId);
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(request);
    }

    private static IEnumerable<string> PropertyNames(string? json)
    {
        using var doc = JsonDocument.Parse(json!);
        return doc.RootElement.EnumerateObject().Select(p => p.Name).ToList();
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
