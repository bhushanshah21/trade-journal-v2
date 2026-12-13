using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TradeJournal.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStockTrades : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trades",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    portfolio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    symbol = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    style = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    style_set_by_user = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    opened_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    planned_entry_price = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: true),
                    setup = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    rating = table.Column<short>(type: "smallint", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    deleted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trades", x => x.id);
                    table.CheckConstraint("ck_trades_planned_entry_positive", "planned_entry_price IS NULL OR planned_entry_price > 0");
                    table.CheckConstraint("ck_trades_rating_range", "rating IS NULL OR rating BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "fk_trades_portfolios_portfolio_id",
                        column: x => x.portfolio_id,
                        principalTable: "portfolios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trades_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trade_fills",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    trade_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    side = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    price = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    fees = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    executed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trade_fills", x => x.id);
                    table.CheckConstraint("ck_trade_fills_fees_not_negative", "fees >= 0");
                    table.CheckConstraint("ck_trade_fills_price_positive", "price > 0");
                    table.CheckConstraint("ck_trade_fills_quantity_positive", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_trade_fills_trades_trade_id",
                        column: x => x.trade_id,
                        principalTable: "trades",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "trade_stops",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    trade_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    set_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    is_initial = table.Column<bool>(type: "boolean", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trade_stops", x => x.id);
                    table.CheckConstraint("ck_trade_stops_price_positive", "price > 0");
                    table.ForeignKey(
                        name: "fk_trade_stops_trades_trade_id",
                        column: x => x.trade_id,
                        principalTable: "trades",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "trade_targets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    trade_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<short>(type: "smallint", nullable: false),
                    price = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trade_targets", x => x.id);
                    table.CheckConstraint("ck_trade_targets_number_range", "number BETWEEN 1 AND 10");
                    table.CheckConstraint("ck_trade_targets_percent_range", "percent > 0 AND percent <= 100");
                    table.CheckConstraint("ck_trade_targets_price_positive", "price > 0");
                    table.ForeignKey(
                        name: "fk_trade_targets_trades_trade_id",
                        column: x => x.trade_id,
                        principalTable: "trades",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_trade_fills_trade_id_executed_at_utc",
                table: "trade_fills",
                columns: new[] { "trade_id", "executed_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ux_trade_stops_trade_id_initial",
                table: "trade_stops",
                column: "trade_id",
                unique: true,
                filter: "is_initial");

            migrationBuilder.CreateIndex(
                name: "ix_trade_targets_trade_id_number",
                table: "trade_targets",
                columns: new[] { "trade_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trades_owner_user_id_portfolio_id",
                table: "trades",
                columns: new[] { "owner_user_id", "portfolio_id" });

            migrationBuilder.CreateIndex(
                name: "ix_trades_owner_user_id_status",
                table: "trades",
                columns: new[] { "owner_user_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_trades_owner_user_id_symbol",
                table: "trades",
                columns: new[] { "owner_user_id", "symbol" });

            migrationBuilder.CreateIndex(
                name: "ix_trades_portfolio_id",
                table: "trades",
                column: "portfolio_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trade_fills");

            migrationBuilder.DropTable(
                name: "trade_stops");

            migrationBuilder.DropTable(
                name: "trade_targets");

            migrationBuilder.DropTable(
                name: "trades");
        }
    }
}
