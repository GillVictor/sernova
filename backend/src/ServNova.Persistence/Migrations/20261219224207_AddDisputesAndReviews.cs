using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDisputesAndReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.CreateTable(
                name: "disputes",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prestation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    opened_by = table.Column<Guid>(type: "uuid", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    handled_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decision = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    decision_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_disputes", x => x.id);
                    table.CheckConstraint("ck_disputes_decided", "status <> 'Resolu' OR (decision IS NOT NULL AND decision_reason IS NOT NULL AND decided_at IS NOT NULL)");
                    table.CheckConstraint("ck_disputes_decision", "decision IN ('ClasseSansSuite', 'Avertissement', 'CorrectionAvis', 'Suspension', 'RevocationPrestation')");
                    table.CheckConstraint("ck_disputes_handled", "status = 'Ouvert' OR handled_by IS NOT NULL");
                    table.CheckConstraint("ck_disputes_parties", "opened_by <> target_id");
                    table.CheckConstraint("ck_disputes_reason", "reason IN ('NonConforme', 'Incomplet', 'Retard', 'Autre')");
                    table.CheckConstraint("ck_disputes_status", "status IN ('Ouvert', 'EnTraitement', 'Resolu')");
                });

            migrationBuilder.CreateTable(
                name: "reviews",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prestation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rating = table.Column<int>(type: "integer", nullable: false),
                    comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reviews", x => x.id);
                    table.CheckConstraint("ck_reviews_parties", "author_id <> target_id");
                    table.CheckConstraint("ck_reviews_rating", "rating BETWEEN 1 AND 5");
                    table.CheckConstraint("ck_reviews_status", "status IN ('Publiee', 'Signalee', 'Masquee')");
                });

            migrationBuilder.CreateTable(
                name: "dispute_evidence",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dispute_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    link = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dispute_evidence", x => x.id);
                    table.CheckConstraint("ck_dispute_evidence_one_source", "(file_id IS NULL) <> (link IS NULL)");
                    table.ForeignKey(
                        name: "fk_dispute_evidence_disputes_dispute_id",
                        column: x => x.dispute_id,
                        principalSchema: "payments",
                        principalTable: "disputes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie', 'CommandeRefusee', 'CommandeExpiree', 'ConditionsValidees', 'ConditionsRefusees', 'PrestationDemarree', 'PrestationRevoquee', 'PaiementAttendu', 'PaiementDeclare', 'PaiementConfirme', 'PaiementNonRecu', 'CommissionDue', 'CommissionReglee', 'MandatApprouve', 'MandatRefuse', 'PrelevementEchoue', 'RepriseProposee', 'EvaluationRecue')");

            migrationBuilder.CreateIndex(
                name: "ix_dispute_evidence_dispute_id",
                schema: "payments",
                table: "dispute_evidence",
                column: "dispute_id");

            migrationBuilder.CreateIndex(
                name: "ix_dispute_evidence_file_id",
                schema: "payments",
                table: "dispute_evidence",
                column: "file_id",
                filter: "file_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_disputes_prestation_id",
                schema: "payments",
                table: "disputes",
                column: "prestation_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_disputes_status_opened_at",
                schema: "payments",
                table: "disputes",
                columns: new[] { "status", "opened_at" });

            migrationBuilder.CreateIndex(
                name: "ix_reviews_prestation_id_author_id",
                schema: "payments",
                table: "reviews",
                columns: new[] { "prestation_id", "author_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reviews_target_id_status",
                schema: "payments",
                table: "reviews",
                columns: new[] { "target_id", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dispute_evidence",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "reviews",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "disputes",
                schema: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie', 'CommandeRefusee', 'CommandeExpiree', 'ConditionsValidees', 'ConditionsRefusees', 'PrestationDemarree', 'PrestationRevoquee', 'PaiementAttendu', 'PaiementDeclare', 'PaiementConfirme', 'PaiementNonRecu', 'CommissionDue', 'CommissionReglee', 'MandatApprouve', 'MandatRefuse', 'PrelevementEchoue', 'RepriseProposee')");
        }
    }
}
