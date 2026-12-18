using Npgsql;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Journal plan task 4: the AddJournal migration, its indexes, check, unique and foreign key constraints (criteria 2, 3, 7).</summary>
[Collection(PostgresCollection.Name)]
public sealed class JournalSchemaTests(PostgresFixture fixture)
{
    private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public async Task The_migration_creates_the_journal_tables_and_indexes()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();

        var tables = await ReadStringsAsync(connection, "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_name LIKE 'trade%'");
        tables.Should().BeEquivalentTo(
            "trades", "trade_fills", "trade_stops", "trade_targets", "trade_labels", "trade_label_links", "trade_screenshots", "trade_screenshot_contents");

        var indexes = await ReadStringsAsync(connection, "SELECT indexdef FROM pg_indexes WHERE tablename LIKE 'trade%'");
        indexes.Should().Contain(i => i.Contains("ux_trade_labels_owner_kind_name", StringComparison.Ordinal) && i.Contains("UNIQUE", StringComparison.Ordinal)
            && i.Contains("(owner_user_id, kind, normalized_name)", StringComparison.Ordinal));
        indexes.Should().Contain(i => i.Contains("ux_trade_label_links_trade_id_label_id", StringComparison.Ordinal) && i.Contains("UNIQUE", StringComparison.Ordinal));
        indexes.Should().Contain(i => i.Contains("ix_trade_label_links_label_id", StringComparison.Ordinal));
        indexes.Should().Contain(i => i.Contains("ix_trade_screenshots_trade_id_sequence", StringComparison.Ordinal));
        indexes.Should().Contain(i => i.Contains("ix_trades_owner_user_id_closed_at_utc", StringComparison.Ordinal));
        indexes.Should().Contain(i => i.Contains("ix_trades_owner_user_id_opened_at_utc", StringComparison.Ordinal));
        indexes.Should().Contain(i => i.Contains("ix_trades_owner_user_id_upper_setup", StringComparison.Ordinal)
            && i.Contains("upper((setup)::text)", StringComparison.Ordinal));

        var types = await ReadStringsAsync(connection,
            "SELECT attname || ' ' || format_type(atttypid, atttypmod) FROM pg_attribute WHERE attrelid IN ('trade_screenshots'::regclass, 'trade_screenshot_contents'::regclass, 'trade_labels'::regclass) AND attnum > 0 AND NOT attisdropped");
        types.Should().Contain(["sha256 character(64)", "bytes bytea", "size_bytes integer", "sequence smallint", "caption character varying(200)", "name character varying(40)", "normalized_name character varying(40)"]);
    }

    [Theory]
    [InlineData("INSERT INTO trade_screenshots (id, trade_id, owner_user_id, format, size_bytes, sha256, uploaded_at_utc, sequence) VALUES (gen_random_uuid(), @t, @o, 'Png', 0, @h, now(), 0)", "ck_trade_screenshots_size_bytes_range")]
    [InlineData("INSERT INTO trade_screenshots (id, trade_id, owner_user_id, format, size_bytes, sha256, uploaded_at_utc, sequence) VALUES (gen_random_uuid(), @t, @o, 'Png', 5242881, @h, now(), 0)", "ck_trade_screenshots_size_bytes_range")]
    [InlineData("INSERT INTO trade_screenshots (id, trade_id, owner_user_id, format, size_bytes, sha256, uploaded_at_utc, sequence) VALUES (gen_random_uuid(), @t, @o, 'Png', 10, @h, now(), 10)", "ck_trade_screenshots_sequence_range")]
    [InlineData("INSERT INTO trade_screenshots (id, trade_id, owner_user_id, format, size_bytes, sha256, uploaded_at_utc, sequence) VALUES (gen_random_uuid(), @t, @o, 'Png', 10, @h, now(), -1)", "ck_trade_screenshots_sequence_range")]
    [InlineData("INSERT INTO trade_screenshots (id, trade_id, owner_user_id, format, size_bytes, sha256, uploaded_at_utc, sequence) VALUES (gen_random_uuid(), gen_random_uuid(), @o, 'Png', 10, @h, now(), 0)", "fk_trade_screenshots_trades_trade_id")]
    [InlineData("INSERT INTO trade_labels (id, owner_user_id, kind, name, normalized_name, created_at_utc, updated_at_utc) VALUES (gen_random_uuid(), @o, 'Tag', 'breakout', 'BREAKOUT', now(), now())", "ux_trade_labels_owner_kind_name")]
    [InlineData("INSERT INTO trade_label_links (id, trade_id, owner_user_id, label_id) VALUES (gen_random_uuid(), @t, @o, @l)", "ux_trade_label_links_trade_id_label_id")]
    [InlineData("INSERT INTO trade_label_links (id, trade_id, owner_user_id, label_id) VALUES (gen_random_uuid(), @t, @o, gen_random_uuid())", "fk_trade_label_links_trade_labels_label_id")]
    [InlineData("DELETE FROM trade_labels WHERE id = @l", "fk_trade_label_links_trade_labels_label_id")]
    [InlineData("INSERT INTO trade_screenshot_contents (screenshot_id, owner_user_id, bytes) VALUES (gen_random_uuid(), @o, '\\x89')", "fk_trade_screenshot_contents_trade_screenshots_screenshot_id")]
    public async Task Constraints_reject_bad_rows_at_the_database(string sql, string constraint)
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var (tradeId, ownerId, labelId) = await SeedTradeWithTagAsync(host);

        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("t", tradeId);
        command.Parameters.AddWithValue("o", ownerId);
        command.Parameters.AddWithValue("l", labelId);
        command.Parameters.AddWithValue("h", Hash);

        var act = () => command.ExecuteNonQueryAsync();

        (await act.Should().ThrowAsync<PostgresException>()).Which.ConstraintName.Should().Be(constraint);
    }

    [Fact]
    public async Task A_tag_and_a_mistake_can_share_a_name_and_two_users_can_too()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var (_, ownerId, _) = await SeedTradeWithTagAsync(host);
        var other = await host.CreateUserAsync("other@example.com", roles: Roles.User);

        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection, "INSERT INTO trade_labels (id, owner_user_id, kind, name, normalized_name, created_at_utc, updated_at_utc) VALUES (gen_random_uuid(), @o, 'Mistake', 'Breakout', 'BREAKOUT', now(), now())", ownerId);
        await ExecuteAsync(connection, "INSERT INTO trade_labels (id, owner_user_id, kind, name, normalized_name, created_at_utc, updated_at_utc) VALUES (gen_random_uuid(), @o, 'Tag', 'Breakout', 'BREAKOUT', now(), now())", other.Id);

        (await ReadStringsAsync(connection, "SELECT kind FROM trade_labels")).Should().HaveCount(3);
    }

    [Fact]
    public async Task Deleting_a_screenshot_deletes_its_bytes()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var (tradeId, ownerId, _) = await SeedTradeWithTagAsync(host);
        var screenshotId = Guid.NewGuid();

        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();
        await using (var insert = new NpgsqlCommand(
            "INSERT INTO trade_screenshots (id, trade_id, owner_user_id, format, size_bytes, sha256, uploaded_at_utc, sequence) VALUES (@s, @t, @o, 'Png', 1, @h, now(), 0);"
            + "INSERT INTO trade_screenshot_contents (screenshot_id, owner_user_id, bytes) VALUES (@s, @o, '\\x89');",
            connection))
        {
            insert.Parameters.AddWithValue("s", screenshotId);
            insert.Parameters.AddWithValue("t", tradeId);
            insert.Parameters.AddWithValue("o", ownerId);
            insert.Parameters.AddWithValue("h", Hash);
            await insert.ExecuteNonQueryAsync();
        }

        (await ReadStringsAsync(connection, "SELECT screenshot_id::text FROM trade_screenshot_contents")).Should().ContainSingle();
        await ExecuteAsync(connection, $"DELETE FROM trade_screenshots WHERE id = '{screenshotId}'", ownerId);

        (await ReadStringsAsync(connection, "SELECT screenshot_id::text FROM trade_screenshot_contents")).Should().BeEmpty();
    }

    private static async Task<(Guid TradeId, Guid OwnerId, Guid LabelId)> SeedTradeWithTagAsync(TestHost host)
    {
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        Guid tradeId;
        await using (var scope = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User)))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            var portfolioId = await dispatcher.Send(new CreatePortfolioCommand("Main", "USD", 25_000m));
            tradeId = await dispatcher.Send(new CreateTradeCommand(portfolioId, "AAPL", TradeDirection.Long, null, 100m, null, [], null, null, null, null));
        }

        var labelId = Guid.NewGuid();
        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "INSERT INTO trade_labels (id, owner_user_id, kind, name, normalized_name, created_at_utc, updated_at_utc) VALUES (@l, @o, 'Tag', 'Breakout', 'BREAKOUT', now(), now());"
            + "INSERT INTO trade_label_links (id, trade_id, owner_user_id, label_id) VALUES (gen_random_uuid(), @t, @o, @l);",
            connection);
        command.Parameters.AddWithValue("l", labelId);
        command.Parameters.AddWithValue("o", owner.Id);
        command.Parameters.AddWithValue("t", tradeId);
        await command.ExecuteNonQueryAsync();
        return (tradeId, owner.Id, labelId);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, Guid ownerId)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("o", ownerId);
        await command.ExecuteNonQueryAsync();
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
