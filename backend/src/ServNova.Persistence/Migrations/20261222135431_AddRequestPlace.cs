using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRequestPlace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "place",
                schema: "matching",
                table: "requests",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_requests_place",
                schema: "matching",
                table: "requests",
                sql: "place IN ('ADistance', 'EnPresentiel')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_requests_place",
                schema: "matching",
                table: "requests");

            migrationBuilder.DropColumn(
                name: "place",
                schema: "matching",
                table: "requests");
        }
    }
}
