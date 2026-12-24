using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPrestationResume : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resume_proposed_at",
                schema: "transactions",
                table: "prestations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "resumes_prestation_id",
                schema: "matching",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie', 'CommandeRefusee', 'CommandeExpiree', 'ConditionsValidees', 'ConditionsRefusees', 'PrestationDemarree', 'PrestationRevoquee', 'PaiementAttendu', 'PaiementDeclare', 'PaiementConfirme', 'PaiementNonRecu', 'CommissionDue', 'CommissionReglee', 'MandatApprouve', 'MandatRefuse', 'PrelevementEchoue', 'RepriseProposee')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "resume_proposed_at",
                schema: "transactions",
                table: "prestations");

            migrationBuilder.DropColumn(
                name: "resumes_prestation_id",
                schema: "matching",
                table: "orders");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie', 'CommandeRefusee', 'CommandeExpiree', 'ConditionsValidees', 'ConditionsRefusees', 'PrestationDemarree', 'PrestationRevoquee', 'PaiementAttendu', 'PaiementDeclare', 'PaiementConfirme', 'PaiementNonRecu', 'CommissionDue', 'CommissionReglee', 'MandatApprouve', 'MandatRefuse', 'PrelevementEchoue')");
        }
    }
}
