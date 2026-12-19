using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.AlterColumn<string>(
                name: "type",
                schema: "notifications",
                table: "notifications",
                type: "character varying(22)",
                maxLength: 22,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(21)",
                oldMaxLength: 21);

            migrationBuilder.AddColumn<Guid>(
                name: "place_location_id",
                schema: "transactions",
                table: "frozen_terms",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "deliveries",
                schema: "transactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prestation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    courier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    pickup_point = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    pickup_location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dropoff_point = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    dropoff_location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fee = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    code_salt = table.Column<byte[]>(type: "bytea", maxLength: 16, nullable: false),
                    code_attempts = table.Column<int>(type: "integer", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    claimed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    picked_up_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deliveries", x => x.id);
                    table.CheckConstraint("ck_deliveries_attempts", "code_attempts >= 0");
                    table.CheckConstraint("ck_deliveries_courier", "status IN ('EnAttenteLivreur', 'Expiree', 'Annulee') OR courier_id IS NOT NULL");
                    table.CheckConstraint("ck_deliveries_fee", "fee >= 0");
                    table.CheckConstraint("ck_deliveries_status", "status IN ('EnAttenteLivreur', 'PriseEnCharge', 'Ramassee', 'Livree', 'Confirmee', 'Expiree', 'Annulee')");
                    table.ForeignKey(
                        name: "fk_deliveries_prestations_prestation_id",
                        column: x => x.prestation_id,
                        principalSchema: "transactions",
                        principalTable: "prestations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie', 'CommandeRefusee', 'CommandeExpiree', 'ConditionsValidees', 'ConditionsRefusees', 'PrestationDemarree', 'PrestationRevoquee', 'PaiementAttendu', 'PaiementDeclare', 'PaiementConfirme', 'PaiementNonRecu', 'CommissionDue', 'CommissionReglee', 'MandatApprouve', 'MandatRefuse', 'PrelevementEchoue', 'RepriseProposee', 'EvaluationRecue', 'LivraisonDisponible', 'LivraisonPriseEnCharge', 'LivraisonRamassee', 'LivraisonConfirmee', 'LivraisonExpiree', 'LivraisonAnnulee')");

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_courier_id",
                schema: "transactions",
                table: "deliveries",
                column: "courier_id");

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_prestation_id",
                schema: "transactions",
                table: "deliveries",
                column: "prestation_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_status_expires_at",
                schema: "transactions",
                table: "deliveries",
                columns: new[] { "status", "expires_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "deliveries",
                schema: "transactions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "place_location_id",
                schema: "transactions",
                table: "frozen_terms");

            migrationBuilder.AlterColumn<string>(
                name: "type",
                schema: "notifications",
                table: "notifications",
                type: "character varying(21)",
                maxLength: 21,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(22)",
                oldMaxLength: 22);

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie', 'CommandeRefusee', 'CommandeExpiree', 'ConditionsValidees', 'ConditionsRefusees', 'PrestationDemarree', 'PrestationRevoquee', 'PaiementAttendu', 'PaiementDeclare', 'PaiementConfirme', 'PaiementNonRecu', 'CommissionDue', 'CommissionReglee', 'MandatApprouve', 'MandatRefuse', 'PrelevementEchoue', 'RepriseProposee', 'EvaluationRecue')");
        }
    }
}
