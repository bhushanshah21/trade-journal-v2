using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Trades;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Persistence;
using TradeJournal.Infrastructure.Tests.Support;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Options plan task 5: the AddOptionTrades migration, its backfill, check constraints and indexes (criteria 6, 9, 10).</summary>
[Collection(PostgresCollection.Name)]
public sealed class OptionSchemaTests(PostgresFixture fixture)
{
    private const string AddStockTrades = "20261213003308_AddStockTrades";

    [Fact]
    public async Task The_migration_adds_the_option_columns_and_indexes()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();

        var trades = await ReadStringsAsync(connection,
            "SELECT attname || ' ' || format_type(atttypid, atttypmod) || ' ' || attnotnull FROM pg_attribute " +
            "WHERE attrelid = 'trades'::regclass AND attname IN ('multiplier', 'option_type', 'strike_price', 'expiration_date')");
        trades.Should().BeEquivalentTo(
            "multiplier integer true",
            "option_type character varying(4) false",
            "strike_price numeric(19,4) false",
            "expiration_date date false");

        var defaults = await ReadStringsAsync(connection,
            "SELECT table_name || '.' || column_name || '=' || column_default FROM information_schema.columns " +
            "WHERE (table_name = 'trades' AND column_name = 'multiplier') OR (table_name = 'trade_fills' AND column_name = 'reason')");
        defaults.Should().BeEquivalentTo("trades.multiplier=1", "trade_fills.reason='Trade'::character varying");

        var indexes = await ReadStringsAsync(connection, "SELECT indexdef FROM pg_indexes WHERE tablename = 'trades'");
        indexes.Should().Contain(i => i.Contains("ix_trades_owner_user_id_instrument", StringComparison.Ordinal));
        indexes.Should().Contain(i => i.Contains("ix_trades_owner_user_id_expiration_date", StringComparison.Ordinal)
            && i.Contains("WHERE ((instrument)::text = 'Option'::text)", StringComparison.Ordinal));

        var checks = await ReadStringsAsync(connection, "SELECT conname FROM pg_constraint WHERE conrelid = 'trade_fills'::regclass AND contype = 'c'");
        checks.Should().Contain("ck_trade_fills_price_by_reason").And.NotContain("ck_trade_fills_price_positive");
    }

    [Theory]
    [InlineData("UPDATE trades SET strike_price = 200 WHERE id = @t", "ck_trades_instrument_fields")]
    [InlineData("UPDATE trades SET multiplier = 100 WHERE id = @t", "ck_trades_instrument_fields")]
    [InlineData("UPDATE trades SET instrument = 'Option' WHERE id = @t", "ck_trades_instrument_fields")]
    [InlineData("UPDATE trades SET instrument = 'Option', option_type = 'Call', strike_price = 200, expiration_date = '2027-01-15', multiplier = 0 WHERE id = @t", "ck_trades_instrument_fields")]
    [InlineData("UPDATE trades SET instrument = 'Option', option_type = 'Call', strike_price = 200, expiration_date = '2027-01-15', multiplier = 10001 WHERE id = @t", "ck_trades_instrument_fields")]
    [InlineData("UPDATE trades SET instrument = 'Option', option_type = 'Call', strike_price = 0, expiration_date = '2027-01-15', multiplier = 100 WHERE id = @t", "ck_trades_strike_positive")]
    [InlineData("INSERT INTO trade_fills (id, trade_id, owner_user_id, side, quantity, price, fees, executed_at_utc, created_at_utc, sequence) VALUES (gen_random_uuid(), @t, @o, 'Buy', 1, 0, 0, now(), now(), 9)", "ck_trade_fills_price_by_reason")]
    [InlineData("INSERT INTO trade_fills (id, trade_id, owner_user_id, side, quantity, price, fees, executed_at_utc, created_at_utc, sequence, reason) VALUES (gen_random_uuid(), @t, @o, 'Sell', 1, 0, 0, now(), now(), 9, 'Exercised')", "ck_trade_fills_price_by_reason")]
    [InlineData("INSERT INTO trade_fills (id, trade_id, owner_user_id, side, quantity, price, fees, executed_at_utc, created_at_utc, sequence, reason) VALUES (gen_random_uuid(), @t, @o, 'Sell', 1, 0.5, 0, now(), now(), 9, 'Expired')", "ck_trade_fills_price_by_reason")]
    public async Task Check_constraints_reject_bad_option_rows_at_the_database(string sql, string constraint)
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        Guid tradeId;
        await using (var scope = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User)))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            var portfolioId = await dispatcher.Send(new CreatePortfolioCommand("Main", "USD", 25_000m));
            tradeId = await dispatcher.Send(new CreateTradeCommand(portfolioId, "AAPL", TradeDirection.Long, null, 100m, null, [], null, null, null, null));
        }

        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("t", tradeId);
        command.Parameters.AddWithValue("o", owner.Id);

        var act = () => command.ExecuteNonQueryAsync();

        (await act.Should().ThrowAsync<PostgresException>()).Which.ConstraintName.Should().Be(constraint);
    }

    [Fact]
    public async Task An_expiry_fill_at_zero_and_a_valid_option_row_are_accepted()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var owner = await host.CreateUserAsync("owner@example.com", roles: Roles.User);
        Guid tradeId;
        await using (var scope = host.Scope(TestHost.Principal(owner.Id, owner.Email!, Roles.User)))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            var portfolioId = await dispatcher.Send(new CreatePortfolioCommand("Main", "USD", 25_000m));
            tradeId = await dispatcher.Send(new CreateTradeCommand(portfolioId, "AAPL", TradeDirection.Long, null, 100m, null, [], null, null, null, null));
        }

        await using var connection = new NpgsqlConnection(host.ConnectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection,
            "UPDATE trades SET instrument = 'Option', option_type = 'Call', strike_price = 200, expiration_date = '2027-01-15', multiplier = 100 WHERE id = @t",
            tradeId, owner.Id);
        await ExecuteAsync(connection,
            "INSERT INTO trade_fills (id, trade_id, owner_user_id, side, quantity, price, fees, executed_at_utc, created_at_utc, sequence, reason) " +
            "VALUES (gen_random_uuid(), @t, @o, 'Sell', 1, 0, 0, now(), now(), 9, 'Expired')",
            tradeId, owner.Id);
    }

    [Fact]
    public async Task Criterion_10_stock_trades_from_before_the_migration_get_multiplier_1_and_reason_trade_with_the_same_figures()
    {
        var connectionString = await fixture.CreateEmptyDatabaseAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>();
        DependencyInjection.ConfigureDbContext(options, connectionString);
        await using (var context = new AppDbContext(options.Options))
        {
            await context.GetService<IMigrator>().MigrateAsync(AddStockTrades);
        }

        var owner = Guid.CreateVersion7();
        var portfolio = Guid.CreateVersion7();
        var trade = Guid.CreateVersion7();
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await ExecuteAsync(connection,
                "INSERT INTO users (id, user_name, normalized_user_name, email, normalized_email, email_confirmed, phone_number_confirmed, " +
                "two_factor_enabled, lockout_enabled, access_failed_count) VALUES (@o, 'old@example.com', 'OLD@EXAMPLE.COM', 'old@example.com', " +
                "'OLD@EXAMPLE.COM', true, false, false, true, 0)", trade, owner);
            await ExecuteAsync(connection,
                $"INSERT INTO portfolios (id, owner_user_id, name, currency_code, starting_balance, created_at_utc, updated_at_utc) " +
                $"VALUES ('{portfolio}', @o, 'Main', 'USD', 25000, now(), now())", trade, owner);
            await ExecuteAsync(connection,
                $"INSERT INTO trades (id, owner_user_id, portfolio_id, instrument, symbol, direction, style, style_set_by_user, status, opened_at_utc, " +
                $"closed_at_utc, planned_entry_price, created_at_utc, updated_at_utc) VALUES (@t, @o, '{portfolio}', 'Stock', 'AAPL', 'Long', 'Day', " +
                $"false, 'Closed', '2026-12-07 15:00Z', '2026-12-07 16:00Z', 100, '2026-12-07 14:00Z', '2026-12-07 16:00Z')", trade, owner);
            await ExecuteAsync(connection,
                "INSERT INTO trade_stops (id, trade_id, owner_user_id, price, set_at_utc, is_initial, sequence) VALUES (gen_random_uuid(), @t, @o, 95, now(), true, 1)",
                trade, owner);
            await ExecuteAsync(connection,
                "INSERT INTO trade_fills (id, trade_id, owner_user_id, side, quantity, price, fees, executed_at_utc, created_at_utc, sequence) VALUES " +
                "(gen_random_uuid(), @t, @o, 'Buy', 100, 100, 1, '2026-12-07 15:00Z', now(), 1), " +
                "(gen_random_uuid(), @t, @o, 'Sell', 100, 110, 1, '2026-12-07 16:00Z', now(), 2)",
                trade, owner);
        }

        await using (var context = new AppDbContext(options.Options))
        {
            await context.Database.MigrateAsync();
            (await context.Database.GetAppliedMigrationsAsync()).Should().Contain(m => m.EndsWith("_AddOptionTrades", StringComparison.Ordinal));
        }

        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync();
            (await ReadStringsAsync(connection, "SELECT instrument || ' ' || multiplier || ' ' || coalesce(option_type, '-') FROM trades"))
                .Should().Equal("Stock 1 -");
            (await ReadStringsAsync(connection, "SELECT reason FROM trade_fills")).Should().Equal("Trade", "Trade");
        }

        await using var host = await TestHost.CreateAsync(fixture, connectionString: connectionString);
        await using var scope = host.Scope(TestHost.Principal(owner, "old@example.com", Roles.User));
        var detail = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new GetMyTradeQuery(trade));

        detail.Instrument.Should().Be(InstrumentType.Stock);
        detail.Metrics.TotalEntryCost.Should().Be(10_000m);
        detail.Metrics.GrossPnl.Should().Be(1_000m);
        detail.Metrics.NetPnl.Should().Be(998m);
        detail.Metrics.InitialRisk.Should().Be(500m);
        detail.Metrics.RMultiple.Should().Be(998m / 500m);
        detail.Metrics.RiskPercent.Should().Be(2m);
        detail.Metrics.PositionSizePercent.Should().Be(40m);
    }

    [Fact]
    public async Task The_model_matches_the_migrations()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        await using var context = host.RawContext();

        context.Database.HasPendingModelChanges().Should().BeFalse();
        (await context.Database.GetAppliedMigrationsAsync()).Should().Contain(m => m.EndsWith("_AddOptionTrades", StringComparison.Ordinal));
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, Guid trade, Guid owner)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("t", trade);
        command.Parameters.AddWithValue("o", owner);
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
