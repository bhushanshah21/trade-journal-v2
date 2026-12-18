using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TradeJournal.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJournal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trade_labels",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trade_labels", x => x.id);
                    table.ForeignKey(
                        name: "fk_trade_labels_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trade_screenshots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    trade_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    format = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    size_bytes = table.Column<int>(type: "integer", nullable: false),
                    sha256 = table.Column<string>(type: "character(64)", nullable: false),
                    caption = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    uploaded_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sequence = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trade_screenshots", x => x.id);
                    table.CheckConstraint("ck_trade_screenshots_sequence_range", "sequence BETWEEN 0 AND 9");
                    table.CheckConstraint("ck_trade_screenshots_size_bytes_range", "size_bytes BETWEEN 1 AND 5242880");
                    table.ForeignKey(
                        name: "fk_trade_screenshots_trades_trade_id",
                        column: x => x.trade_id,
                        principalTable: "trades",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "trade_label_links",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    trade_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trade_label_links", x => x.id);
                    table.ForeignKey(
                        name: "fk_trade_label_links_trade_labels_label_id",
                        column: x => x.label_id,
                        principalTable: "trade_labels",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trade_label_links_trades_trade_id",
                        column: x => x.trade_id,
                        principalTable: "trades",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "trade_screenshot_contents",
                columns: table => new
                {
                    screenshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bytes = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trade_screenshot_contents", x => x.screenshot_id);
                    table.ForeignKey(
                        name: "fk_trade_screenshot_contents_trade_screenshots_screenshot_id",
                        column: x => x.screenshot_id,
                        principalTable: "trade_screenshots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_trades_owner_user_id_closed_at_utc",
                table: "trades",
                columns: new[] { "owner_user_id", "closed_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_trades_owner_user_id_opened_at_utc",
                table: "trades",
                columns: new[] { "owner_user_id", "opened_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_trade_label_links_label_id",
                table: "trade_label_links",
                column: "label_id");

            migrationBuilder.CreateIndex(
                name: "ux_trade_label_links_trade_id_label_id",
                table: "trade_label_links",
                columns: new[] { "trade_id", "label_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_trade_labels_owner_kind_name",
                table: "trade_labels",
                columns: new[] { "owner_user_id", "kind", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trade_screenshots_trade_id_sequence",
                table: "trade_screenshots",
                columns: new[] { "trade_id", "sequence" });

            // Setups are filtered and grouped ignoring case; EF can't model an expression index.
            migrationBuilder.Sql("CREATE INDEX ix_trades_owner_user_id_upper_setup ON trades (owner_user_id, upper(setup));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_trades_owner_user_id_upper_setup;");

            migrationBuilder.DropTable(
                name: "trade_label_links");

            migrationBuilder.DropTable(
                name: "trade_screenshot_contents");

            migrationBuilder.DropTable(
                name: "trade_labels");

            migrationBuilder.DropTable(
                name: "trade_screenshots");

            migrationBuilder.DropIndex(
                name: "ix_trades_owner_user_id_closed_at_utc",
                table: "trades");

            migrationBuilder.DropIndex(
                name: "ix_trades_owner_user_id_opened_at_utc",
                table: "trades");
        }
    }
}
