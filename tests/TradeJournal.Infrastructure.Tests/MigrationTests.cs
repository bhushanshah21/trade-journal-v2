using Microsoft.EntityFrameworkCore;
using TradeJournal.Domain.Settings;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

[Collection(PostgresCollection.Name)]
public sealed class MigrationTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Migration_seeds_trade_target_count_of_three()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await using var context = host.RawContext();

        var setting = await context.AppSettings.SingleAsync(s => s.Key == AppSettingKeys.TradeTargetCount);

        setting.Value.Should().Be("3");
    }

    [Fact]
    public async Task Model_has_no_pending_changes_against_the_migration()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await using var context = host.RawContext();

        context.Database.HasPendingModelChanges().Should().BeFalse();
    }
}
