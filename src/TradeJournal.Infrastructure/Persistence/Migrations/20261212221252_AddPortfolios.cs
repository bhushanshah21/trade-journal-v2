using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TradeJournal.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPortfolios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "portfolios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    currency_code = table.Column<string>(type: "char(3)", nullable: false),
                    starting_balance = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    deleted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_portfolios", x => x.id);
                    table.CheckConstraint("ck_portfolios_currency_code_format", "currency_code ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_portfolios_starting_balance_positive", "starting_balance > 0");
                    table.ForeignKey(
                        name: "fk_portfolios_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_portfolios_owner_user_id",
                table: "portfolios",
                column: "owner_user_id");

            // Names are unique per owner, ignoring case, among portfolios that aren't deleted. An expression index can't
            // be modelled in EF, so it is created here; PortfolioConfiguration.ActiveNameIndex holds its name.
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ux_portfolios_owner_lower_name_active ON portfolios (owner_user_id, lower(name)) WHERE is_deleted = false;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_portfolios_owner_lower_name_active;");

            migrationBuilder.DropTable(
                name: "portfolios");
        }
    }
}
