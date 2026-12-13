using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Persistence;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>
/// Plan tasks 7 and 13 against PostgreSQL: the trade repository, the audit trail of fills, stops, targets and the trade
/// itself, hide-$ redaction, concurrency and rollback (acceptance criteria 1, 5, 11, 14, 16, 18 to 23).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class TradeLifecycleTests(PostgresFixture fixture)
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    private static readonly string[] TradeTypes = [nameof(Trade), nameof(TradeFill), nameof(TradeStop), nameof(TradeTarget)];

    [Fact]
    public async Task Creating_a_planned_trade_audits_the_trade_its_stop_and_its_targets_in_one_request()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));

        var id = await SendAsync(host, owner, Planned(portfolioId), "corr-create");

        var rows = await TradeAuditAsync(host);
        rows.Should().OnlyContain(r => r.Action == AuditAction.Create && r.CorrelationId == "corr-create" && r.OwnerUserId == owner.Id && r.UserId == owner.Id);
        rows.Select(r => r.EntityType).Should().BeEquivalentTo(nameof(Trade), nameof(TradeStop), nameof(TradeTarget), nameof(TradeTarget));
        using var trade = JsonDocument.Parse(rows.Single(r => r.EntityType == nameof(Trade)).AfterJson!);
        trade.RootElement.GetProperty("Symbol").GetString().Should().Be("AAPL");
        trade.RootElement.GetProperty("Direction").GetString().Should().Be("Long");
        trade.RootElement.GetProperty("Status").GetString().Should().Be("Planned");
        trade.RootElement.TryGetProperty("Version", out _).Should().BeFalse();
        rows.Single(r => r.EntityType == nameof(TradeStop)).AfterJson.Compact().Should().Contain("\"Price\":95").And.Contain("\"IsInitial\":true");

        var dto = await SendAsync(host, owner, new GetMyTradeQuery(id));
        dto.Targets.Select(t => t.PlannedR).Should().Equal(2m, 4m);
    }

    [Fact]
    public async Task The_first_buy_audits_the_fill_create_and_the_trade_update_with_one_correlation_id()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, Planned(portfolioId));
        var version = (await SendAsync(host, owner, new GetMyTradeQuery(id))).Version;

        await SendAsync(host, owner, new AddFillCommand(id, FillSide.Buy, 100m, null, 100m, 1m, T0, version), "corr-buy");

        var rows = (await TradeAuditAsync(host)).Where(r => r.CorrelationId == "corr-buy").ToList();
        rows.Select(r => (r.EntityType, r.Action)).Should().BeEquivalentTo([(nameof(TradeFill), AuditAction.Create), (nameof(Trade), AuditAction.Update)]);
        var update = rows.Single(r => r.EntityType == nameof(Trade));
        update.BeforeJson.Compact().Should().Contain("\"Status\":\"Planned\"");
        update.AfterJson.Compact().Should().Contain("\"Status\":\"Open\"").And.Contain("OpenedAtUtc");
        var fill = rows.Single(r => r.EntityType == nameof(TradeFill));
        fill.AfterJson.Compact().Should().Contain("\"Side\":\"Buy\"").And.Contain("\"Quantity\":100").And.Contain("\"Fees\":1");

        var dto = await SendAsync(host, owner, new GetMyTradeQuery(id));
        dto.Status.Should().Be(TradeStatus.Open);
        dto.Version.Should().NotBe(version);
    }

    [Fact]
    public async Task Editing_only_the_price_of_a_fill_keeps_quantity_and_fees_and_audits_only_the_price()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, Planned(portfolioId, new FirstFillInput(100m, 100m, 1.25m, T0)));
        await SendAsync(host, owner, new SetHideDollarAmountsCommand(true));
        var dto = await SendAsync(host, owner, new GetMyTradeQuery(id));
        dto.Fills.Single().Quantity.Should().BeNull();

        await SendAsync(host, owner, new UpdateFillCommand(id, dto.Fills[0].Id, FillSide.Buy, null, 101m, null, T0, dto.Version), "corr-edit");

        await using var raw = host.RawContext();
        (await raw.TradeFills.AsNoTracking().SingleAsync()).Should().BeEquivalentTo(new { Quantity = 100m, Fees = 1.25m, Price = 101m });
        var fillUpdate = (await TradeAuditAsync(host)).Single(r => r.CorrelationId == "corr-edit" && r.EntityType == nameof(TradeFill));
        fillUpdate.Action.Should().Be(AuditAction.Update);
        PropertyNames(fillUpdate.AfterJson).Should().BeEquivalentTo("Id", "Price");
        PropertyNames(fillUpdate.BeforeJson).Should().BeEquivalentTo("Id", "Price");
    }

    [Fact]
    public async Task Deleting_the_last_exit_reopens_the_trade_and_audits_the_fill_delete_with_its_values()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, Planned(portfolioId, new FirstFillInput(100m, 100m, 0m, T0)));
        var exitId = await SendAsync(host, owner, new AddFillCommand(id, FillSide.Sell, null, 100m, 110m, 2m, T0.AddHours(1), (await SendAsync(host, owner, new GetMyTradeQuery(id))).Version));
        var closed = await SendAsync(host, owner, new GetMyTradeQuery(id));
        closed.Status.Should().Be(TradeStatus.Closed);

        await SendAsync(host, owner, new DeleteFillCommand(id, exitId, closed.Version), "corr-delete");

        (await SendAsync(host, owner, new GetMyTradeQuery(id))).Status.Should().Be(TradeStatus.Open);
        var rows = (await TradeAuditAsync(host)).Where(r => r.CorrelationId == "corr-delete").ToList();
        var delete = rows.Single(r => r.EntityType == nameof(TradeFill));
        delete.Action.Should().Be(AuditAction.Delete);
        delete.EntityKey.Should().Be(exitId.ToString());
        delete.AfterJson.Should().BeNull();
        delete.BeforeJson.Compact().Should().Contain("\"Side\":\"Sell\"").And.Contain("\"Price\":110").And.Contain("\"Quantity\":100");
        rows.Single(r => r.EntityType == nameof(Trade)).AfterJson.Compact().Should().Contain("\"Status\":\"Open\"");
        await using var raw = host.RawContext();
        (await raw.TradeFills.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Closing_on_the_next_new_york_date_makes_an_automatic_style_swing_with_an_audit_update()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var sameDay = await SendAsync(host, owner, Planned(portfolioId, new FirstFillInput(100m, 100m, 0m, T0)));
        var nextDay = await SendAsync(host, owner, Planned(portfolioId, new FirstFillInput(100m, 100m, 0m, T0)));

        await SendAsync(host, owner, new AddFillCommand(sameDay, FillSide.Sell, null, 100m, 105m, 0m, T0.AddHours(5), (await SendAsync(host, owner, new GetMyTradeQuery(sameDay))).Version));
        await SendAsync(host, owner, new AddFillCommand(nextDay, FillSide.Sell, null, 100m, 105m, 0m, T0.AddDays(1), (await SendAsync(host, owner, new GetMyTradeQuery(nextDay))).Version), "corr-swing");

        (await SendAsync(host, owner, new GetMyTradeQuery(sameDay))).Style.Should().Be(TradeStyle.Day);
        var swing = await SendAsync(host, owner, new GetMyTradeQuery(nextDay));
        swing.Style.Should().Be(TradeStyle.Swing);
        swing.StyleSetByUser.Should().BeFalse();
        var update = (await TradeAuditAsync(host)).Single(r => r.CorrelationId == "corr-swing" && r.EntityType == nameof(Trade));
        update.Action.Should().Be(AuditAction.Update);
        update.BeforeJson.Compact().Should().Contain("\"Style\":\"Day\"");
        update.AfterJson.Compact().Should().Contain("\"Style\":\"Swing\"").And.Contain("\"Status\":\"Closed\"");
    }

    [Fact]
    public async Task Stop_moves_and_undo_are_audited_and_the_history_is_kept()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, Planned(portfolioId, new FirstFillInput(100m, 100m, 0m, T0)));

        await SendAsync(host, owner, new MoveStopCommand(id, 98m, (await SendAsync(host, owner, new GetMyTradeQuery(id))).Version), "corr-move");
        await SendAsync(host, owner, new MoveStopCommand(id, 101m, (await SendAsync(host, owner, new GetMyTradeQuery(id))).Version));
        await SendAsync(host, owner, new UndoStopMoveCommand(id, (await SendAsync(host, owner, new GetMyTradeQuery(id))).Version), "corr-undo");

        var dto = await SendAsync(host, owner, new GetMyTradeQuery(id));
        dto.Stops.Select(s => (s.Price, s.IsInitial, s.IsActive)).Should().Equal((95m, true, false), (98m, false, true));
        dto.Metrics.InitialStop.Should().Be(95m);
        dto.Metrics.ActiveStop.Should().Be(98m);
        var rows = await TradeAuditAsync(host);
        rows.Should().Contain(r => r.CorrelationId == "corr-move" && r.EntityType == nameof(TradeStop) && r.Action == AuditAction.Create);
        rows.Should().Contain(r => r.CorrelationId == "corr-undo" && r.EntityType == nameof(TradeStop) && r.Action == AuditAction.Delete
            && r.BeforeJson!.Contains("101", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Delete_and_restore_are_soft_and_audited_and_the_portfolio_rules_hold()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, Planned(portfolioId, new FirstFillInput(10m, 100m, 0m, T0)));
        var portfolio = await SendAsync(host, owner, new GetMyPortfolioQuery(portfolioId));

        await FluentActions.Awaiting(() => SendAsync(host, owner, new DeletePortfolioCommand(portfolioId, portfolio.Version)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.PortfolioHasTrades);
        await FluentActions.Awaiting(() => SendAsync(host, owner, new UpdatePortfolioCommand(portfolioId, "Main", "EUR", 25_000m, portfolio.Version)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.CurrencyLocked);

        await SendAsync(host, owner, new DeleteTradeCommand(id, (await SendAsync(host, owner, new GetMyTradeQuery(id))).Version));
        await using (var raw = host.RawContext())
        {
            var row = await raw.Trades.IgnoreQueryFilters().AsNoTracking().SingleAsync();
            row.Should().BeEquivalentTo(new { IsDeleted = true, DeletedByUserId = (Guid?)owner.Id });
            (await raw.TradeFills.CountAsync()).Should().Be(1, "a deleted trade keeps its fills");
        }

        var sql = host.Logs.Entries.Where(e => e.Category == "Microsoft.EntityFrameworkCore.Database.Command").Select(e => e.Message).ToList();
        sql.Should().NotContain(m => m.Contains("DELETE FROM trades", StringComparison.OrdinalIgnoreCase));

        await SendAsync(host, owner, new RestoreTradeCommand(id));
        var actions = (await TradeAuditAsync(host)).Where(r => r.EntityType == nameof(Trade)).Select(r => r.Action).ToList();
        actions.Should().EndWith([AuditAction.Delete, AuditAction.Restore]);

        await SendAsync(host, owner, new DeleteTradeCommand(id, (await SendAsync(host, owner, new GetMyTradeQuery(id))).Version));
        await SendAsync(host, owner, new DeletePortfolioCommand(portfolioId, portfolio.Version));
        (await SendAsync(host, owner, new ListMyPortfoliosQuery())).Should().BeEmpty();
    }

    [Fact]
    public async Task The_admin_audit_viewer_redacts_fill_quantity_and_fees_while_the_owner_hides_amounts()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        await SendAsync(host, owner, Planned(portfolioId, new FirstFillInput(123m, 100m, 4.56m, T0)));
        var filter = new GetAuditEntriesQuery(new AuditEntryFilter(EntityType: nameof(TradeFill)));

        await SendAsync(host, owner, new SetHideDollarAmountsCommand(true));
        var hidden = (await SendAsync(host, admin, filter)).Items.Should().ContainSingle().Subject;
        hidden.MoneyRedacted.Should().BeTrue();
        hidden.AfterJson.Compact().Should().Contain("\"Quantity\":null").And.Contain("\"Fees\":null").And.Contain("\"Price\":100")
            .And.NotContain("123").And.NotContain("4.56");

        await SendAsync(host, owner, new SetHideDollarAmountsCommand(false));
        var shown = (await SendAsync(host, admin, filter)).Items.Single();
        shown.MoneyRedacted.Should().BeFalse();
        shown.AfterJson.Should().Contain("123").And.Contain("4.56");

        (await SendAsync(host, admin, new GetAuditEntityTypesQuery())).Should().Contain(TradeTypes);
    }

    [Fact]
    public async Task Another_user_or_an_admin_cant_reach_a_trade_and_nothing_is_changed_or_audited()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, Planned(portfolioId, new FirstFillInput(10m, 100m, 0m, T0)));
        var dto = await SendAsync(host, owner, new GetMyTradeQuery(id));
        var auditBefore = (await TradeAuditAsync(host)).Count;

        (await SendAsync(host, admin, new ListMyTradesQuery(new TradeListFilter(null, null, null, null, null, true)))).Items.Should().BeEmpty();
        var attempts = new Func<Task>[]
        {
            () => SendAsync(host, admin, new GetMyTradeQuery(id)),
            () => SendAsync(host, admin, new AddFillCommand(id, FillSide.Sell, 5m, null, 101m, 0m, T0.AddHours(1), dto.Version)),
            () => SendAsync(host, admin, new UpdateFillCommand(id, dto.Fills[0].Id, FillSide.Buy, 1m, 1m, 0m, T0, dto.Version)),
            () => SendAsync(host, admin, new DeleteTradeCommand(id, dto.Version)),
        };
        foreach (var attempt in attempts)
        {
            await attempt.Should().ThrowAsync<NotFoundException>();
        }

        await FluentActions.Awaiting(() => SendAsync(host, admin, Planned(portfolioId)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage(TradeMessages.ChoosePortfolio);
        (await TradeAuditAsync(host)).Should().HaveCount(auditBefore);
        (await SendAsync(host, owner, new GetMyTradeQuery(id))).Version.Should().Be(dto.Version);
    }

    [Fact]
    public async Task Two_tabs_saving_the_same_version_the_second_is_refused()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, Planned(portfolioId, new FirstFillInput(10m, 100m, 0m, T0)));
        var tabOne = await SendAsync(host, owner, new GetMyTradeQuery(id));
        var tabTwo = await SendAsync(host, owner, new GetMyTradeQuery(id));

        await SendAsync(host, owner, new AddFillCommand(id, FillSide.Buy, 5m, null, 101m, 0m, T0.AddHours(1), tabOne.Version));
        var act = () => SendAsync(host, owner, new UpdateTradeDetailsCommand(id, null, 100m, "Tab two", null, null, tabTwo.Version));

        await act.Should().ThrowAsync<ConcurrencyException>().WithMessage("This trade was changed somewhere else. Reload and try again.");
        (await SendAsync(host, owner, new GetMyTradeQuery(id))).Setup.Should().Be("Breakout");
    }

    [Fact]
    public async Task A_child_change_between_load_and_save_is_caught_by_the_trade_row_version()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var id = await SendAsync(host, owner, Planned(portfolioId, new FirstFillInput(10m, 100m, 0m, T0)));
        var now = DateTimeOffset.UtcNow;

        await using var first = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User));
        await using var second = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User));
        var repoOne = first.ServiceProvider.GetRequiredService<ITradeRepository>();
        var repoTwo = second.ServiceProvider.GetRequiredService<ITradeRepository>();
        var one = (await repoOne.GetForUpdateAsync(id, owner.Id, false, default))!;
        var two = (await repoTwo.GetForUpdateAsync(id, owner.Id, false, default))!;

        one.AddFill(FillSide.Sell, Quantity.Create(10m), Price.Create(110m), 0m, T0.AddHours(1), now);
        await repoOne.SaveChangesAsync(default);
        two.AddFill(FillSide.Buy, Quantity.Create(10m), Price.Create(99m), 0m, T0.AddHours(2), now);
        var act = () => repoTwo.SaveChangesAsync(default);

        await act.Should().ThrowAsync<ConcurrencyException>();
        await using var raw = host.RawContext();
        (await raw.TradeFills.CountAsync()).Should().Be(2);
        (await raw.Trades.AsNoTracking().SingleAsync()).Status.Should().Be(TradeStatus.Closed);
    }

    [Fact]
    public async Task A_failure_later_in_the_same_save_rolls_back_the_trade_its_children_and_their_audit_rows()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var portfolioId = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));

        await using (var scope = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User)))
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var context = await factory.CreateDbContextAsync();
            var good = new Trade(owner.Id, portfolioId, Symbol.Create("AAPL"), TradeDirection.Long, null, Price.Create(100m), null, null, null, T0);
            good.AddFill(FillSide.Buy, Quantity.Create(10m), Price.Create(100m), 0m, T0, T0);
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

    [Fact]
    public async Task The_repository_filters_by_owner_status_symbol_and_date_and_pages_newest_first()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("a@example.com", roles: Roles.User);
        var b = await host.CreateUserAsync("b@example.com", roles: Roles.User);
        var aPortfolio = await SendAsync(host, a, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var bPortfolio = await SendAsync(host, b, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var older = await SendAsync(host, a, Planned(aPortfolio, new FirstFillInput(1m, 100m, 0m, T0)) with { Symbol = "MSFT" });
        var newer = await SendAsync(host, a, Planned(aPortfolio, new FirstFillInput(1m, 100m, 0m, T0.AddDays(1))) with { Symbol = "MSTR" });
        await SendAsync(host, a, Planned(aPortfolio));
        await SendAsync(host, b, Planned(bPortfolio, new FirstFillInput(1m, 100m, 0m, T0)) with { Symbol = "MSFT" });

        await using var scope = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.User));
        var repo = scope.ServiceProvider.GetRequiredService<ITradeRepository>();

        var open = await repo.ListForOwnerAsync(a.Id, new TradeListFilter(null, TradeStatus.Open, "ms", null, null, false), 0, 10, default);
        open.Items.Select(t => t.Id).Should().Equal(newer, older);
        open.Items.Should().OnlyContain(t => t.Fills.Count == 1);
        (await repo.ListForOwnerAsync(a.Id, new TradeListFilter(null, null, null, T0.AddHours(12), T0.AddDays(2), false), 0, 10, default))
            .Items.Select(t => t.Id).Should().Equal(newer);
        var page = await repo.ListForOwnerAsync(a.Id, new TradeListFilter(aPortfolio, null, null, null, null, false), 1, 2, default);
        page.TotalCount.Should().Be(3);
        page.Items.Should().ContainSingle();
        (await repo.GetForOwnerAsync(older, b.Id, true, default)).Should().BeNull();
        (await repo.PortfolioHasTradesAsync(aPortfolio, false, default)).Should().BeTrue();
        (await repo.PortfolioHasTradesAsync(Guid.NewGuid(), true, default)).Should().BeFalse();
    }

    private static CreateTradeCommand Planned(Guid portfolioId, FirstFillInput? fill = null) =>
        new(portfolioId, "aapl", TradeDirection.Long, null, 100m, 95m, [new TargetRow(1, 110m, 50m), new TargetRow(2, 120m, 50m)], "Breakout", null, 4, fill);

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
}
