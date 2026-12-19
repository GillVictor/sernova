using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRequestsAndProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "requests",
                schema: "matching",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    deadline = table.Column<DateOnly>(type: "date", nullable: true),
                    budget = table.Column<long>(type: "bigint", nullable: true),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recipient_count = table.Column<int>(type: "integer", nullable: false),
                    max_proposals = table.Column<int>(type: "integer", nullable: false),
                    active_proposals = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_requests", x => x.id);
                    table.CheckConstraint("ck_requests_budget", "budget IS NULL OR budget > 0");
                    table.CheckConstraint("ck_requests_cap", "max_proposals > 0 AND active_proposals >= 0 AND active_proposals <= max_proposals");
                    table.CheckConstraint("ck_requests_expires", "expires_at > created_at");
                    table.CheckConstraint("ck_requests_status", "status IN ('Ouverte', 'Attribuee', 'Expiree', 'Fermee')");
                });

            migrationBuilder.CreateTable(
                name: "proposals",
                schema: "matching",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price = table.Column<long>(type: "bigint", nullable: false),
                    deposit = table.Column<long>(type: "bigint", nullable: true),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    delay = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    conditions = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    set_aside_by_selection = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_proposals", x => x.id);
                    table.CheckConstraint("ck_proposals_deposit", "deposit IS NULL OR (deposit > 0 AND deposit < price)");
                    table.CheckConstraint("ck_proposals_price", "price > 0");
                    table.CheckConstraint("ck_proposals_status", "status IN ('Active', 'Retenue', 'NonRetenue', 'Retiree')");
                    table.ForeignKey(
                        name: "fk_proposals_requests_request_id",
                        column: x => x.request_id,
                        principalSchema: "matching",
                        principalTable: "requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_proposals_provider_id_status",
                schema: "matching",
                table: "proposals",
                columns: new[] { "provider_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_proposals_request_id_provider_id",
                schema: "matching",
                table: "proposals",
                columns: new[] { "request_id", "provider_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_proposals_one_selected",
                schema: "matching",
                table: "proposals",
                column: "request_id",
                unique: true,
                filter: "status = 'Retenue'");

            migrationBuilder.CreateIndex(
                name: "ix_requests_category_id_status_expires_at",
                schema: "matching",
                table: "requests",
                columns: new[] { "category_id", "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_requests_client_id_status",
                schema: "matching",
                table: "requests",
                columns: new[] { "client_id", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "proposals",
                schema: "matching");

            migrationBuilder.DropTable(
                name: "requests",
                schema: "matching");
        }
    }
}
