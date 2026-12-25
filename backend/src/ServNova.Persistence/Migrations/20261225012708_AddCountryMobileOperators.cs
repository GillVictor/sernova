using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCountryMobileOperators : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_webhook_events_operator",
                schema: "payments",
                table: "webhook_events");

            migrationBuilder.DropCheckConstraint(
                name: "ck_provider_profiles_mobile_money_operator",
                schema: "accounts",
                table: "provider_profiles");

            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_operator",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_mandates_operator",
                schema: "payments",
                table: "mandates");

            migrationBuilder.DropCheckConstraint(
                name: "ck_courier_profiles_mobile_money_operator",
                schema: "accounts",
                table: "courier_profiles");

            migrationBuilder.AddColumn<string>(
                name: "mobile_operators",
                schema: "accounts",
                table: "countries",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "MTN,Airtel"); // the only country until now is Congo (D92)

            migrationBuilder.AddCheckConstraint(
                name: "ck_webhook_events_operator",
                schema: "payments",
                table: "webhook_events",
                sql: "operator IN ('MTN', 'Airtel', 'Orange')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_provider_profiles_mobile_money_operator",
                schema: "accounts",
                table: "provider_profiles",
                sql: "mobile_money_operator IN ('MTN', 'Airtel', 'Orange')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_operator",
                schema: "payments",
                table: "payments",
                sql: "operator IN ('MTN', 'Airtel', 'Orange')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_mandates_operator",
                schema: "payments",
                table: "mandates",
                sql: "operator IN ('MTN', 'Airtel', 'Orange')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_courier_profiles_mobile_money_operator",
                schema: "accounts",
                table: "courier_profiles",
                sql: "mobile_money_operator IN ('MTN', 'Airtel', 'Orange')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_webhook_events_operator",
                schema: "payments",
                table: "webhook_events");

            migrationBuilder.DropCheckConstraint(
                name: "ck_provider_profiles_mobile_money_operator",
                schema: "accounts",
                table: "provider_profiles");

            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_operator",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_mandates_operator",
                schema: "payments",
                table: "mandates");

            migrationBuilder.DropCheckConstraint(
                name: "ck_courier_profiles_mobile_money_operator",
                schema: "accounts",
                table: "courier_profiles");

            migrationBuilder.DropColumn(
                name: "mobile_operators",
                schema: "accounts",
                table: "countries");

            migrationBuilder.AddCheckConstraint(
                name: "ck_webhook_events_operator",
                schema: "payments",
                table: "webhook_events",
                sql: "operator IN ('MTN', 'Airtel')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_provider_profiles_mobile_money_operator",
                schema: "accounts",
                table: "provider_profiles",
                sql: "mobile_money_operator IN ('MTN', 'Airtel')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_operator",
                schema: "payments",
                table: "payments",
                sql: "operator IN ('MTN', 'Airtel')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_mandates_operator",
                schema: "payments",
                table: "mandates",
                sql: "operator IN ('MTN', 'Airtel')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_courier_profiles_mobile_money_operator",
                schema: "accounts",
                table: "courier_profiles",
                sql: "mobile_money_operator IN ('MTN', 'Airtel')");
        }
    }
}
