using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCourierPositions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "courier_positions",
                schema: "transactions",
                columns: table => new
                {
                    delivery_id = table.Column<Guid>(type: "uuid", nullable: false),
                    latitude = table.Column<double>(type: "double precision", nullable: false),
                    longitude = table.Column<double>(type: "double precision", nullable: false),
                    accuracy_meters = table.Column<int>(type: "integer", nullable: true),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_courier_positions", x => x.delivery_id);
                    table.CheckConstraint("ck_courier_positions_latitude", "latitude BETWEEN -90 AND 90");
                    table.CheckConstraint("ck_courier_positions_longitude", "longitude BETWEEN -180 AND 180");
                    table.ForeignKey(
                        name: "fk_courier_positions_deliveries_delivery_id",
                        column: x => x.delivery_id,
                        principalSchema: "transactions",
                        principalTable: "deliveries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_courier_positions_received_at",
                schema: "transactions",
                table: "courier_positions",
                column: "received_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "courier_positions",
                schema: "transactions");
        }
    }
}
