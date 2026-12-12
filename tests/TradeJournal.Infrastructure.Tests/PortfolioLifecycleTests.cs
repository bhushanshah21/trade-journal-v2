using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Preferences;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Portfolios;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Persistence;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>
/// Plan tasks 5 and 10 against PostgreSQL: the repository, the audit trail of the portfolio lifecycle, hide-$
/// redaction, concurrency and rollback (acceptance criteria 1, 3 to 14).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PortfolioLifecycleTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Create_update_delete_and_restore_are_each_audited_with_the_right_action_owner_and_json()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);

        var id = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000.00m));
        var created = await SendAsync(host, owner, new GetMyPortfolioQuery(id));
        created.Version.Should().NotBe(0u);

        await SendAsync(host, owner, new UpdatePortfolioCommand(id, "Long term", "USD", 30_000m, created.Version));
        var updated = await SendAsync(host, owner, new GetMyPortfolioQuery(id));
        updated.UpdatedAtUtc.Should().BeOnOrAfter(created.UpdatedAtUtc);
        updated.Version.Should().NotBe(created.Version);

        await SendAsync(host, owner, new DeletePortfolioCommand(id, updated.Version));
        await SendAsync(host, owner, new RestorePortfolioCommand(id));

        var rows = await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(Portfolio)));
        rows.Select(r => r.Action).Should().Equal(AuditAction.Create, AuditAction.Update, AuditAction.Delete, AuditAction.Restore);
        rows.Should().OnlyContain(r => r.EntityKey == id.ToString() && r.OwnerUserId == owner.Id && r.UserId == owner.Id && r.UserName == "owner@example.com");

        // 1: Create has every field in after JSON and no before JSON; the version is not audited.
        var create = rows[0];
        create.BeforeJson.Should().BeNull();
        using (var after = JsonDocument.Parse(create.AfterJson!))
        {
            var root = after.RootElement;
            root.GetProperty("Id").GetGuid().Should().Be(id);
            root.GetProperty("OwnerUserId").GetGuid().Should().Be(owner.Id);
            root.GetProperty("Name").GetString().Should().Be("Main");
            root.GetProperty("CurrencyCode").GetString().Should().Be("USD");
            root.GetProperty("StartingBalance").GetDecimal().Should().Be(25_000m);
            root.GetProperty("IsDeleted").GetBoolean().Should().BeFalse();
            root.TryGetProperty("CreatedAtUtc", out _).Should().BeTrue();
            root.TryGetProperty("Version", out _).Should().BeFalse();
        }

        // 5: Update holds only the changed fields plus the key.
        var update = rows[1];
        PropertyNames(update.AfterJson).Should().BeEquivalentTo("Id", "Name", "StartingBalance", "UpdatedAtUtc");
        PropertyNames(update.BeforeJson).Should().BeEquivalentTo("Id", "Name", "StartingBalance", "UpdatedAtUtc");
        update.BeforeJson.Compact().Should().Contain("\"Name\":\"Main\"");
        update.AfterJson.Compact().Should().Contain("\"Name\":\"Long term\"");

        // 7 and 8: the soft-delete flip, as Delete then Restore.
        rows[2].AfterJson.Compact().Should().Contain("\"IsDeleted\":true").And.Contain(owner.Id.ToString());
        rows[3].AfterJson.Compact().Should().Contain("\"IsDeleted\":false");
    }

    [Fact]
    public async Task Delete_keeps_the_row_with_the_soft_delete_fields_and_never_issues_a_sql_delete()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var id = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 100m));
        var dto = await SendAsync(host, owner, new GetMyPortfolioQuery(id));

        await SendAsync(host, owner, new DeletePortfolioCommand(id, dto.Version));

        await using var raw = host.RawContext();
        var row = await raw.Portfolios.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == id);
        row.IsDeleted.Should().BeTrue();
        row.DeletedByUserId.Should().Be(owner.Id);
        row.DeletedAtUtc.Should().NotBeNull();
        (await raw.Portfolios.AnyAsync(p => p.Id == id)).Should().BeFalse("the query filter hides deleted rows");

        (await raw.Portfolios.IgnoreQueryFilters().CountAsync()).Should().Be(1);

        var sql = host.Logs.Entries.Where(e => e.Category == "Microsoft.EntityFrameworkCore.Database.Command").Select(e => e.Message).ToList();
        sql.Should().Contain(m => m.Contains("UPDATE portfolios", StringComparison.Ordinal), "the delete is an update of the soft-delete fields");
        sql.Should().NotContain(m => m.Contains("DELETE FROM portfolios", StringComparison.OrdinalIgnoreCase));

        (await SendAsync(host, owner, new ListMyPortfoliosQuery())).Should().BeEmpty();
        (await SendAsync(host, owner, new ListMyPortfoliosQuery(IncludeDeleted: true))).Should().ContainSingle().Which.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task The_repository_filters_by_owner_and_lifts_the_deleted_filter_only_on_request()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("a@example.com", roles: Roles.User);
        var b = await host.CreateUserAsync("b@example.com", roles: Roles.User);
        var aMain = await SendAsync(host, a, new CreatePortfolioCommand("Main", "USD", 100m));
        var aOld = await SendAsync(host, a, new CreatePortfolioCommand("Old", "USD", 100m));
        await SendAsync(host, a, new DeletePortfolioCommand(aOld, (await SendAsync(host, a, new GetMyPortfolioQuery(aOld))).Version));
        await SendAsync(host, b, new CreatePortfolioCommand("Main", "USD", 100m));

        await using var scope = host.Scope(TestHost.Principal(a.Id, a.Email!, Roles.User));
        var repo = scope.ServiceProvider.GetRequiredService<IPortfolioRepository>();

        (await repo.ListForOwnerAsync(a.Id, includeDeleted: false, default)).Select(p => p.Id).Should().Equal(aMain);
        (await repo.ListForOwnerAsync(a.Id, includeDeleted: true, default)).Select(p => p.Name).Should().Equal("Main", "Old");
        (await repo.GetForOwnerAsync(aOld, a.Id, includeDeleted: false, default)).Should().BeNull();
        (await repo.GetForOwnerAsync(aOld, a.Id, includeDeleted: true, default)).Should().NotBeNull();
        (await repo.GetForOwnerAsync(aMain, b.Id, includeDeleted: true, default)).Should().BeNull();
        (await repo.FindActiveNameAsync(a.Id, " MAIN ", null, default)).Should().Be("Main");
        (await repo.FindActiveNameAsync(a.Id, "main", aMain, default)).Should().BeNull();
        (await repo.FindActiveNameAsync(a.Id, "old", null, default)).Should().BeNull("deleted portfolios don't hold a name");
    }

    [Fact]
    public async Task Another_user_or_an_admin_cant_reach_a_portfolio_and_nothing_is_changed_or_audited()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var id = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 100m));
        var version = (await SendAsync(host, owner, new GetMyPortfolioQuery(id))).Version;
        var auditBefore = (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(Portfolio)))).Count;

        (await SendAsync(host, admin, new ListMyPortfoliosQuery(IncludeDeleted: true))).Should().BeEmpty();
        var attempts = new Func<Task>[]
        {
            () => SendAsync(host, admin, new GetMyPortfolioQuery(id)),
            () => SendAsync(host, admin, new UpdatePortfolioCommand(id, "Hijacked", "USD", 1m, version)),
            () => SendAsync(host, admin, new DeletePortfolioCommand(id, version)),
            () => SendAsync(host, admin, new RestorePortfolioCommand(id)),
        };
        foreach (var attempt in attempts)
        {
            await attempt.Should().ThrowAsync<NotFoundException>();
        }

        (await SendAsync(host, owner, new GetMyPortfolioQuery(id))).Should().BeEquivalentTo(new { Name = "Main", StartingBalance = (decimal?)100m, Version = version });
        (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(Portfolio)))).Should().HaveCount(auditBefore);
    }

    [Fact]
    public async Task Racing_creates_with_the_same_name_end_with_one_portfolio_and_a_clear_message()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Capture(() =>
            SendAsync(host, owner, new CreatePortfolioCommand(i % 2 == 0 ? "Main" : "MAIN", "USD", 100m)))));

        results.Count(r => r is null).Should().Be(1);
        results.Where(r => r is not null).Should().OnlyContain(r => r is BusinessRuleException && r.Message.StartsWith("You already have a portfolio named", StringComparison.Ordinal));
        await using var raw = host.RawContext();
        (await raw.Portfolios.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_duplicate_caught_only_by_the_unique_index_becomes_the_same_business_rule_message()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 100m));

        await using var scope = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User));
        var repo = scope.ServiceProvider.GetRequiredService<IPortfolioRepository>();
        repo.Add(new Portfolio(owner.Id, PortfolioName.Create("main"), Currency.Default, 1m, DateTimeOffset.UtcNow));

        var act = () => repo.SaveChangesAsync(default);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("You already have a portfolio named main.");
        (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(Portfolio)))).Should().ContainSingle();
    }

    [Fact]
    public async Task A_name_freed_by_a_delete_can_be_used_again_and_restore_into_a_clash_is_refused()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var first = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 100m));
        await SendAsync(host, owner, new DeletePortfolioCommand(first, (await SendAsync(host, owner, new GetMyPortfolioQuery(first))).Version));

        await SendAsync(host, owner, new CreatePortfolioCommand("main", "EUR", 200m));

        var act = () => SendAsync(host, owner, new RestorePortfolioCommand(first));
        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("You already have a portfolio named main. Rename one*");
        (await SendAsync(host, owner, new ListMyPortfoliosQuery(IncludeDeleted: true))).Should().HaveCount(2);
        (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(Portfolio) && e.Action == AuditAction.Restore))).Should().BeEmpty();
    }

    [Fact]
    public async Task With_hiding_on_a_rename_keeps_the_balance_and_its_audit_row_has_no_balance()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var id = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        await SendAsync(host, owner, new SetHideDollarAmountsCommand(true));

        var dto = await SendAsync(host, owner, new GetMyPortfolioQuery(id));
        dto.StartingBalance.Should().BeNull();
        dto.AmountsHidden.Should().BeTrue();
        await SendAsync(host, owner, new UpdatePortfolioCommand(id, "Renamed", dto.CurrencyCode, null, dto.Version));

        await using var raw = host.RawContext();
        (await raw.Portfolios.AsNoTracking().SingleAsync(p => p.Id == id)).StartingBalance.Should().Be(25_000m);
        var update = (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(Portfolio) && e.Action == AuditAction.Update))).Single();
        update.AfterJson.Should().NotContain("StartingBalance");
        update.BeforeJson.Should().NotContain("StartingBalance");
        (await SendAsync(host, owner, new ListMyPortfoliosQuery())).Should().OnlyContain(d => d.StartingBalance == null && d.AmountsHidden);
    }

    [Fact]
    public async Task The_admin_audit_viewer_redacts_the_balance_while_the_owner_hides_amounts()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var admin = await host.CreateAdminAsync("admin@example.com");
        var id = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 25_000m));
        var dto = await SendAsync(host, owner, new GetMyPortfolioQuery(id));
        await SendAsync(host, owner, new UpdatePortfolioCommand(id, "Main", "USD", 30_000m, dto.Version));
        var filter = new GetAuditEntriesQuery(new AuditEntryFilter(EntityType: nameof(Portfolio)));

        await SendAsync(host, owner, new SetHideDollarAmountsCommand(true));
        var hidden = (await SendAsync(host, admin, filter)).Items;
        hidden.Should().HaveCount(2).And.OnlyContain(e => e.MoneyRedacted);
        foreach (var entry in hidden)
        {
            entry.AfterJson.Compact().Should().Contain("\"StartingBalance\":null").And.NotContain("25000").And.NotContain("30000");
        }

        hidden.Single(e => e.Action == AuditAction.Update).BeforeJson.Compact().Should().Contain("\"StartingBalance\":null");

        await SendAsync(host, owner, new SetHideDollarAmountsCommand(false));
        var shown = (await SendAsync(host, admin, filter)).Items;
        shown.Should().OnlyContain(e => !e.MoneyRedacted);
        shown.Single(e => e.Action == AuditAction.Create).AfterJson.Should().Contain("25000");
        shown.Single(e => e.Action == AuditAction.Update).AfterJson.Should().Contain("30000");
    }

    [Fact]
    public async Task Two_tabs_saving_the_same_version_the_second_is_refused_and_the_first_stands()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var id = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 100m));
        var tabOne = await SendAsync(host, owner, new GetMyPortfolioQuery(id));
        var tabTwo = await SendAsync(host, owner, new GetMyPortfolioQuery(id));

        await SendAsync(host, owner, new UpdatePortfolioCommand(id, "Tab one", "USD", null, tabOne.Version));
        var act = () => SendAsync(host, owner, new UpdatePortfolioCommand(id, "Tab two", "USD", null, tabTwo.Version));

        await act.Should().ThrowAsync<ConcurrencyException>().WithMessage("This portfolio was changed somewhere else. Reload and try again.");
        (await SendAsync(host, owner, new GetMyPortfolioQuery(id))).Name.Should().Be("Tab one");
    }

    [Fact]
    public async Task A_change_between_load_and_save_is_caught_by_the_row_version()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        var id = await SendAsync(host, owner, new CreatePortfolioCommand("Main", "USD", 100m));
        var now = DateTimeOffset.UtcNow;

        await using var first = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User));
        await using var second = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User));
        var repoOne = first.ServiceProvider.GetRequiredService<IPortfolioRepository>();
        var repoTwo = second.ServiceProvider.GetRequiredService<IPortfolioRepository>();
        var one = (await repoOne.GetForUpdateAsync(id, owner.Id, false, default))!;
        var two = (await repoTwo.GetForUpdateAsync(id, owner.Id, false, default))!;

        one.Rename(PortfolioName.Create("One"), now);
        await repoOne.SaveChangesAsync(default);
        two.Rename(PortfolioName.Create("Two"), now);
        var act = () => repoTwo.SaveChangesAsync(default);

        await act.Should().ThrowAsync<ConcurrencyException>();
        await using var raw = host.RawContext();
        (await raw.Portfolios.AsNoTracking().SingleAsync()).Name.Should().Be("One");
        (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(Portfolio) && e.Action == AuditAction.Update))).Should().ContainSingle();
    }

    [Fact]
    public async Task A_failure_later_in_the_same_save_rolls_back_the_portfolio_and_its_audit_row()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);

        await using (var scope = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User)))
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var context = await factory.CreateDbContextAsync();
            context.Portfolios.Add(new Portfolio(owner.Id, PortfolioName.Create("Main"), Currency.Default, 100m, DateTimeOffset.UtcNow));
            context.Portfolios.Add(new Portfolio(owner.Id, PortfolioName.Create("MAIN"), Currency.Default, 200m, DateTimeOffset.UtcNow));

            var act = () => context.SaveChangesAsync();

            await act.Should().ThrowAsync<DbUpdateException>();
        }

        await using var raw = host.RawContext();
        (await raw.Portfolios.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        (await host.AuditRowsAsync(q => q.Where(e => e.EntityType == nameof(Portfolio)))).Should().BeEmpty();
    }

    private static async Task<T> SendAsync<T>(TestHost host, AppUser user, IRequest<T> request)
    {
        var roles = user.Email!.StartsWith("admin", StringComparison.Ordinal) ? new[] { Roles.Admin, Roles.User } : [Roles.User];
        await using var scope = host.Scope(TestHost.Principal(user.Id, user.Email!, roles));
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(request);
    }

    private static async Task<Exception?> Capture(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private static IEnumerable<string> PropertyNames(string? json)
    {
        using var doc = JsonDocument.Parse(json!);
        return doc.RootElement.EnumerateObject().Select(p => p.Name).ToList();
    }
}
