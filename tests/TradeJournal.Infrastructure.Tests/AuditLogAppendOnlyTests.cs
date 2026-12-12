using Microsoft.EntityFrameworkCore;
using Npgsql;
using TradeJournal.Application.Settings;
using TradeJournal.Domain.Settings;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Acceptance criterion 11: PostgreSQL rejects UPDATE, DELETE and TRUNCATE on audit.audit_log.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AuditLogAppendOnlyTests(PostgresFixture fixture)
{
    [Theory]
    [InlineData("UPDATE audit.audit_log SET user_name = 'tampered'")]
    [InlineData("DELETE FROM audit.audit_log")]
    [InlineData("TRUNCATE audit.audit_log")]
    [InlineData("DELETE FROM audit.audit_log WHERE id = -1")]
    public async Task Database_rejects_changes_to_audit_rows(string sql)
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await WriteOneAuditRowAsync(host);
        var before = await host.AuditRowsAsync();

        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        var act = () => command.ExecuteNonQueryAsync();

        (await act.Should().ThrowAsync<PostgresException>())
            .Which.MessageText.Should().Contain("append-only");
        var after = await host.AuditRowsAsync();
        after.Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task Application_code_cannot_modify_or_delete_audit_rows_through_ef()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await WriteOneAuditRowAsync(host);

        await using var scope = host.Scope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<Persistence.AppDbContext>>();
        await using var context = await factory.CreateDbContextAsync();
        var row = await context.AuditEntries.FirstAsync();
        context.AuditEntries.Remove(row);

        var act = () => context.SaveChangesAsync();

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*append-only*");
        (await host.AuditRowsAsync()).Should().HaveCount(1);
    }

    private static async Task WriteOneAuditRowAsync(TestHost host)
    {
        await using var scope = host.Scope();
        await scope.ServiceProvider.GetRequiredService<IAppSettingsRepository>()
            .SetValueAsync(AppSettingKeys.TradeTargetCount, "4", CancellationToken.None);
        (await host.AuditRowsAsync()).Should().HaveCount(1);
    }
}
