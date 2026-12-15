using Npgsql;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Plan task 6: the AddStockTrades migration, its indexes and check constraints.</summary>
[Collection(PostgresCollection.Name)]
public sealed class TradeSchemaTests(PostgresFixture fixture)
{
    [Fact]
    public async Task The_migration_creates_the_four_tables_with_their_indexes()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();

        var tables = await ReadStringsAsync(connection, "SELECT table_name FROM information_schema.tables WHERE table_name LIKE 'trade%'");
        tables.Should().BeEquivalentTo("trades", "trade_fills", "trade_stops", "trade_targets");

        var indexes = await ReadStringsAsync(connection, "SELECT indexdef FROM pg_indexes WHERE tablename LIKE 'trade%'");
        indexes.Should().Contain(i => i.Contains("ux_trade_stops_trade_id_initial", StringComparison.Ordinal)
            && i.Contains("UNIQUE", StringComparison.Ordinal) && i.Contains("WHERE is_initial", StringComparison.Ordinal));
        indexes.Should().Contain(i => i.Contains("ix_trade_targets_trade_id_number", StringComparison.Ordinal) && i.Contains("UNIQUE", StringComparison.Ordinal));
        indexes.Should().Contain(i => i.Contains("ix_trades_owner_user_id_status", StringComparison.Ordinal));
        indexes.Should().Contain(i => i.Contains("ix_trade_fills_trade_id_executed_at_utc", StringComparison.Ordinal));

        var money = await ReadStringsAsync(connection,
            "SELECT format_type(atttypid, atttypmod) FROM pg_attribute WHERE attrelid = 'trade_fills'::regclass AND attname IN ('quantity', 'price', 'fees')");
        money.Should().OnlyContain(t => t == "numeric(19,4)").And.HaveCount(3);
    }

    [Theory]
    [InlineData("INSERT INTO trade_fills (id, trade_id, owner_user_id, side, quantity, price, fees, executed_at_utc, created_at_utc, sequence) VALUES (gen_random_uuid(), @t, @o, 'Buy', 0, 10, 0, now(), now(), 9)", "ck_trade_fills_quantity_positive")]
    [InlineData("INSERT INTO trade_fills (id, trade_id, owner_user_id, side, quantity, price, fees, executed_at_utc, created_at_utc, sequence) VALUES (gen_random_uuid(), @t, @o, 'Buy', 1, -1, 0, now(), now(), 9)", "ck_trade_fills_price_by_reason")]
    [InlineData("INSERT INTO trade_fills (id, trade_id, owner_user_id, side, quantity, price, fees, executed_at_utc, created_at_utc, sequence) VALUES (gen_random_uuid(), @t, @o, 'Buy', 1, 10, -1, now(), now(), 9)", "ck_trade_fills_fees_not_negative")]
    [InlineData("INSERT INTO trade_targets (id, trade_id, owner_user_id, number, price, percent) VALUES (gen_random_uuid(), @t, @o, 11, 10, 10)", "ck_trade_targets_number_range")]
    [InlineData("INSERT INTO trade_targets (id, trade_id, owner_user_id, number, price, percent) VALUES (gen_random_uuid(), @t, @o, 2, 10, 101)", "ck_trade_targets_percent_range")]
    [InlineData("INSERT INTO trade_stops (id, trade_id, owner_user_id, price, set_at_utc, is_initial, sequence) VALUES (gen_random_uuid(), @t, @o, 0, now(), false, 9)", "ck_trade_stops_price_positive")]
    [InlineData("INSERT INTO trade_stops (id, trade_id, owner_user_id, price, set_at_utc, is_initial, sequence) VALUES (gen_random_uuid(), @t, @o, 90, now(), true, 9)", "ux_trade_stops_trade_id_initial")]
    [InlineData("INSERT INTO trade_targets (id, trade_id, owner_user_id, number, price, percent) VALUES (gen_random_uuid(), @t, @o, 1, 10, 10)", "ix_trade_targets_trade_id_number")]
    [InlineData("UPDATE trades SET rating = 6 WHERE id = @t", "ck_trades_rating_range")]
    [InlineData("UPDATE trades SET planned_entry_price = 0 WHERE id = @t", "ck_trades_planned_entry_positive")]
    public async Task Constraints_reject_bad_rows_at_the_database(string sql, string constraint)
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        Guid tradeId;
        await using (var scope = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User)))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            var portfolioId = await dispatcher.Send(new CreatePortfolioCommand("Main", "USD", 25_000m));
            tradeId = await dispatcher.Send(new CreateTradeCommand(
                portfolioId, "AAPL", TradeDirection.Long, null, 100m, 95m, [new TargetRow(1, 110m, 50m)], null, null, null, null));
        }

        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("t", tradeId);
        command.Parameters.AddWithValue("o", owner.Id);

        var act = () => command.ExecuteNonQueryAsync();

        (await act.Should().ThrowAsync<PostgresException>()).Which.ConstraintName.Should().Be(constraint);
    }

    private static async Task<List<string>> ReadStringsAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var result = new List<string>();
        while (await reader.ReadAsync())
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }
}
