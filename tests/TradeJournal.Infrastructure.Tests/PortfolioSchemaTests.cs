using Microsoft.EntityFrameworkCore;
using Npgsql;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Plan task 4: the AddPortfolios migration, its indexes and check constraints (acceptance criteria 2, 3, 4, 16).</summary>
[Collection(PostgresCollection.Name)]
public sealed class PortfolioSchemaTests(PostgresFixture fixture)
{
    [Fact]
    public async Task The_migration_applies_on_an_empty_database_and_creates_the_table_and_indexes()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();

        var indexes = await ReadStringsAsync(connection, "SELECT indexdef FROM pg_indexes WHERE tablename = 'portfolios'");
        indexes.Should().Contain(i => i.Contains("ux_portfolios_owner_lower_name_active", StringComparison.Ordinal)
            && i.Contains("UNIQUE", StringComparison.Ordinal)
            && i.Contains("lower((name)::text)", StringComparison.Ordinal)
            && i.Contains("WHERE (is_deleted = false)", StringComparison.Ordinal));
        indexes.Should().Contain(i => i.Contains("ix_portfolios_owner_user_id", StringComparison.Ordinal));

        var columns = await ReadStringsAsync(connection, "SELECT column_name FROM information_schema.columns WHERE table_name = 'portfolios'");
        columns.Should().NotContain("xmin", "xmin is PostgreSQL's system column, not a real one");
        columns.Should().Contain(["id", "owner_user_id", "name", "currency_code", "starting_balance", "is_deleted", "deleted_at_utc", "deleted_by_user_id"]);

        var balanceType = await ReadStringsAsync(connection,
            "SELECT format_type(atttypid, atttypmod) FROM pg_attribute WHERE attrelid = 'portfolios'::regclass AND attname = 'starting_balance'");
        balanceType.Should().Equal("numeric(19,4)");
    }

    [Theory]
    [InlineData("0", "USD", "ck_portfolios_starting_balance_positive")]
    [InlineData("-5", "USD", "ck_portfolios_starting_balance_positive")]
    [InlineData("100", "usd", "ck_portfolios_currency_code_format")]
    [InlineData("100", "U1D", "ck_portfolios_currency_code_format")]
    public async Task Check_constraints_reject_a_bad_balance_or_currency_at_the_database(string balance, string currency, string constraint)
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com");
        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();

        var act = () => InsertAsync(connection, owner.Id, "Main", currency, decimal.Parse(balance, System.Globalization.CultureInfo.InvariantCulture), deleted: false);

        (await act.Should().ThrowAsync<PostgresException>()).Which.ConstraintName.Should().Be(constraint);
    }

    [Fact]
    public async Task The_unique_index_ignores_case_and_deleted_rows_and_is_per_owner()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com");
        var other = await host.CreateUserAsync("other@example.com");
        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();

        await InsertAsync(connection, owner.Id, "Main", "USD", 100m, deleted: true);
        await InsertAsync(connection, owner.Id, "Main", "USD", 100m, deleted: false);
        await InsertAsync(connection, other.Id, "MAIN", "USD", 100m, deleted: false);

        var act = () => InsertAsync(connection, owner.Id, "mAIN", "USD", 100m, deleted: false);

        (await act.Should().ThrowAsync<PostgresException>()).Which.ConstraintName.Should().Be("ux_portfolios_owner_lower_name_active");
    }

    [Fact]
    public async Task A_portfolio_needs_an_existing_owner()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();

        var act = () => InsertAsync(connection, Guid.NewGuid(), "Main", "USD", 100m, deleted: false);

        (await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task The_model_matches_the_migrations()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await using var context = host.RawContext();

        context.Database.HasPendingModelChanges().Should().BeFalse();
        (await context.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        (await context.Database.GetAppliedMigrationsAsync()).Should().Contain(m => m.EndsWith("_AddPortfolios", StringComparison.Ordinal));
    }

    private static async Task InsertAsync(NpgsqlConnection connection, Guid owner, string name, string currency, decimal balance, bool deleted)
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO portfolios (id, owner_user_id, name, currency_code, starting_balance, created_at_utc, updated_at_utc, is_deleted) " +
            "VALUES (@id, @owner, @name, @currency, @balance, now(), now(), @deleted)",
            connection);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("owner", owner);
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("currency", currency);
        command.Parameters.AddWithValue("balance", balance);
        command.Parameters.AddWithValue("deleted", deleted);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<string>> ReadStringsAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
