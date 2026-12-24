using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.EnsureSchema(
                name: "payments");

            migrationBuilder.CreateTable(
                name: "mandates",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    beneficiary_id = table.Column<Guid>(type: "uuid", nullable: false),
                    @operator = table.Column<string>(name: "operator", type: "character varying(20)", maxLength: 20, nullable: false),
                    masked_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    operator_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ceiling = table.Column<long>(type: "bigint", nullable: true),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mandates", x => x.id);
                    table.CheckConstraint("ck_mandates_operator", "operator IN ('MTN', 'Airtel')");
                    table.CheckConstraint("ck_mandates_status", "status IN ('NonDemande', 'EnAttenteApprobation', 'Approuve', 'Refuse', 'Revoque', 'Expire')");
                });

            migrationBuilder.CreateTable(
                name: "payments",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prestation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prestation_reference = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    beneficiary_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nature = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    commission_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    @operator = table.Column<string>(name: "operator", type: "character varying(20)", maxLength: 20, nullable: true),
                    declared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    not_received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payments", x => x.id);
                    table.CheckConstraint("ck_payments_amount", "amount > 0");
                    table.CheckConstraint("ck_payments_client_not_beneficiary", "client_id <> beneficiary_id");
                    table.CheckConstraint("ck_payments_confirmed_at", "status <> 'Confirme' OR confirmed_at IS NOT NULL");
                    table.CheckConstraint("ck_payments_mode", "mode IN ('Especes', 'MobileMoney')");
                    table.CheckConstraint("ck_payments_mode_when_declared", "status = 'Attendu' OR mode IS NOT NULL");
                    table.CheckConstraint("ck_payments_nature", "nature IN ('Acompte', 'Solde', 'FraisLivraison')");
                    table.CheckConstraint("ck_payments_operator", "operator IN ('MTN', 'Airtel')");
                    table.CheckConstraint("ck_payments_status", "status IN ('Attendu', 'Declare', 'Confirme', 'Conteste')");
                });

            migrationBuilder.CreateTable(
                name: "webhook_events",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    @operator = table.Column<string>(name: "operator", type: "character varying(20)", maxLength: 20, nullable: false),
                    event_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    signature_valid = table.Column<bool>(type: "boolean", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    payload = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_webhook_events", x => x.id);
                    table.CheckConstraint("ck_webhook_events_operator", "operator IN ('MTN', 'Airtel')");
                });

            migrationBuilder.CreateTable(
                name: "commissions",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prestation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prestation_reference = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    beneficiary_id = table.Column<Guid>(type: "uuid", nullable: false),
                    @base = table.Column<long>(name: "base", type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    rank = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    settled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_commissions", x => x.id);
                    table.CheckConstraint("ck_commissions_amount", "amount >= 0 AND base > 0 AND amount <= base");
                    table.CheckConstraint("ck_commissions_due_at", "status <> 'Due' OR due_at IS NOT NULL");
                    table.CheckConstraint("ck_commissions_rank", "rank >= 1");
                    table.CheckConstraint("ck_commissions_status", "status IN ('Exoneree', 'Due', 'Reglee')");
                    table.ForeignKey(
                        name: "fk_commissions_payments_payment_id",
                        column: x => x.payment_id,
                        principalSchema: "payments",
                        principalTable: "payments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "collections",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    commission_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    attempt = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cause = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    operator_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_collections", x => x.id);
                    table.CheckConstraint("ck_collections_attempt", "attempt >= 1");
                    table.CheckConstraint("ck_collections_cause", "status <> 'Echoue' OR cause IS NOT NULL");
                    table.CheckConstraint("ck_collections_status", "status IN ('Initie', 'Reussi', 'Echoue')");
                    table.ForeignKey(
                        name: "fk_collections_commissions_commission_id",
                        column: x => x.commission_id,
                        principalSchema: "payments",
                        principalTable: "commissions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_collections_mandates_mandate_id",
                        column: x => x.mandate_id,
                        principalSchema: "payments",
                        principalTable: "mandates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie', 'CommandeRefusee', 'CommandeExpiree', 'ConditionsValidees', 'ConditionsRefusees', 'PrestationDemarree', 'PrestationRevoquee', 'PaiementAttendu', 'PaiementDeclare', 'PaiementConfirme', 'PaiementNonRecu', 'CommissionDue', 'CommissionReglee', 'MandatApprouve', 'MandatRefuse', 'PrelevementEchoue')");

            migrationBuilder.CreateIndex(
                name: "ix_collections_commission_id_attempt",
                schema: "payments",
                table: "collections",
                columns: new[] { "commission_id", "attempt" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_collections_idempotency_key",
                schema: "payments",
                table: "collections",
                column: "idempotency_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_collections_mandate_id",
                schema: "payments",
                table: "collections",
                column: "mandate_id");

            migrationBuilder.CreateIndex(
                name: "ux_collections_one_success",
                schema: "payments",
                table: "collections",
                column: "commission_id",
                unique: true,
                filter: "status = 'Reussi'");

            migrationBuilder.CreateIndex(
                name: "ix_commissions_beneficiary_id_status",
                schema: "payments",
                table: "commissions",
                columns: new[] { "beneficiary_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_commissions_payment_id",
                schema: "payments",
                table: "commissions",
                column: "payment_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mandates_operator_operator_reference",
                schema: "payments",
                table: "mandates",
                columns: new[] { "operator", "operator_reference" },
                unique: true,
                filter: "operator_reference IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_mandates_one_active",
                schema: "payments",
                table: "mandates",
                column: "beneficiary_id",
                unique: true,
                filter: "status IN ('EnAttenteApprobation', 'Approuve')");

            migrationBuilder.CreateIndex(
                name: "ix_payments_beneficiary_id_status",
                schema: "payments",
                table: "payments",
                columns: new[] { "beneficiary_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_payments_client_id_status",
                schema: "payments",
                table: "payments",
                columns: new[] { "client_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_payments_prestation_id_nature_beneficiary_id",
                schema: "payments",
                table: "payments",
                columns: new[] { "prestation_id", "nature", "beneficiary_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_webhook_events_operator_event_id",
                schema: "payments",
                table: "webhook_events",
                columns: new[] { "operator", "event_id" },
                unique: true,
                filter: "signature_valid");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "collections",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "webhook_events",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "commissions",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "mandates",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "payments",
                schema: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie', 'CommandeRefusee', 'CommandeExpiree', 'ConditionsValidees', 'ConditionsRefusees', 'PrestationDemarree', 'PrestationRevoquee')");
        }
    }
}
