using Microsoft.Extensions.DependencyInjection.Extensions;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Preferences;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Auditing;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Acceptance criterion 13 end to end: the admin audit query nulls [Money] fields when the owner hides them.</summary>
[Collection(PostgresCollection.Name)]
public sealed class MoneyRedactionTests(PostgresFixture fixture)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Admin_sees_money_only_when_the_owner_does_not_hide_it(bool ownerHides)
    {
        var connectionString = await fixture.CreateEmptyDatabaseAsync();
        await using (var setup = new TestAppDbContext(AuditInterceptorTests.WidgetOptions(connectionString, interceptor: null)))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        await using var host = await TestHost.CreateAsync(
            fixture,
            connectionString: connectionString,
            configure: s => s.TryAddSingleton<IMoneyFieldCatalog>(new ReflectionMoneyFieldCatalog([typeof(TestWidget).Assembly])));
        var owner = await host.CreateUserAsync("owner@example.com", "Passw0rd!x", Roles.User);
        var admin = await host.CreateAdminAsync("admin@example.com");

        await using (var scope = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User)))
        {
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SetHideDollarAmountsCommand(ownerHides));
            await using var context = new TestAppDbContext(AuditInterceptorTests.WidgetOptions(connectionString, scope.ServiceProvider.GetRequiredService<AuditSaveChangesInterceptor>()));
            context.Widgets.Add(new TestWidget { OwnerUserId = owner.Id, Name = "acct", Amount = 98765.43m });
            await context.SaveChangesAsync();
        }

        await using var adminScope = host.Scope(TestHost.Principal(admin.Id, admin.Email!, Roles.Admin));
        var dispatcher = adminScope.ServiceProvider.GetRequiredService<IDispatcher>();
        var list = await dispatcher.Send(new GetAuditEntriesQuery(new AuditEntryFilter(EntityType: nameof(TestWidget))));
        var row = list.Items.Single();
        var single = await dispatcher.Send(new GetAuditEntryQuery(row.Id));

        foreach (var dto in new[] { row, single! })
        {
            dto.MoneyRedacted.Should().Be(ownerHides);
            if (ownerHides)
            {
                dto.AfterJson.Compact().Should().Contain("\"Amount\":null").And.NotContain("98765.43");
            }
            else
            {
                dto.AfterJson.Should().Contain("98765.43");
            }

            dto.AfterJson.Should().Contain("acct", "non-money fields are never redacted");
        }
    }
}
