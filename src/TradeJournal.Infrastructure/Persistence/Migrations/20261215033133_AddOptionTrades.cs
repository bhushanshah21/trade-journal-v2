using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TradeJournal.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOptionTrades : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_trade_fills_price_positive",
                table: "trade_fills");

            migrationBuilder.AddColumn<DateOnly>(
                name: "expiration_date",
                table: "trades",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "multiplier",
                table: "trades",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "option_type",
                table: "trades",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "strike_price",
                table: "trades",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reason",
                table: "trade_fills",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Trade");

            migrationBuilder.CreateIndex(
                name: "ix_trades_owner_user_id_expiration_date",
                table: "trades",
                columns: new[] { "owner_user_id", "expiration_date" },
                filter: "instrument = 'Option'");

            migrationBuilder.CreateIndex(
                name: "ix_trades_owner_user_id_instrument",
                table: "trades",
                columns: new[] { "owner_user_id", "instrument" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_trades_instrument_fields",
                table: "trades",
                sql: "(instrument = 'Stock' AND option_type IS NULL AND strike_price IS NULL AND expiration_date IS NULL AND multiplier = 1) OR (instrument = 'Option' AND option_type IS NOT NULL AND strike_price IS NOT NULL AND expiration_date IS NOT NULL AND multiplier BETWEEN 1 AND 10000)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trades_strike_positive",
                table: "trades",
                sql: "strike_price IS NULL OR strike_price > 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trade_fills_price_by_reason",
                table: "trade_fills",
                sql: "(reason = 'Expired' AND price = 0) OR (reason <> 'Expired' AND price > 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_trades_owner_user_id_expiration_date",
                table: "trades");

            migrationBuilder.DropIndex(
                name: "ix_trades_owner_user_id_instrument",
                table: "trades");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trades_instrument_fields",
                table: "trades");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trades_strike_positive",
                table: "trades");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trade_fills_price_by_reason",
                table: "trade_fills");

            migrationBuilder.DropColumn(
                name: "expiration_date",
                table: "trades");

            migrationBuilder.DropColumn(
                name: "multiplier",
                table: "trades");

            migrationBuilder.DropColumn(
                name: "option_type",
                table: "trades");

            migrationBuilder.DropColumn(
                name: "strike_price",
                table: "trades");

            migrationBuilder.DropColumn(
                name: "reason",
                table: "trade_fills");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trade_fills_price_positive",
                table: "trade_fills",
                sql: "price > 0");
        }
    }
}
