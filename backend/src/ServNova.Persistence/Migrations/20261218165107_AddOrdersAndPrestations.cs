using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrdersAndPrestations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.EnsureSchema(
                name: "transactions");

            migrationBuilder.EnsureSchema(
                name: "matching");

            migrationBuilder.CreateSequence(
                name: "order_number",
                schema: "matching");

            migrationBuilder.CreateSequence(
                name: "prestation_number",
                schema: "transactions");

            migrationBuilder.CreateTable(
                name: "idempotency_records",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    status_code = table.Column<int>(type: "integer", nullable: false),
                    response_body = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idempotency_records", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "orders",
                schema: "matching",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    offer_title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    handover_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    desired_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    planned_payment_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    details = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cancelled_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_orders", x => x.id);
                    table.CheckConstraint("ck_orders_client_not_provider", "client_id <> provider_id");
                    table.CheckConstraint("ck_orders_handover_mode", "handover_mode IN ('RetraitClient', 'LivraisonVendeur', 'LivraisonPlateforme')");
                    table.CheckConstraint("ck_orders_planned_payment_mode", "planned_payment_mode IN ('Especes', 'MobileMoney')");
                    table.CheckConstraint("ck_orders_status", "status IN ('EnAttente', 'Acceptee', 'Annulee', 'Expiree')");
                });

            migrationBuilder.CreateTable(
                name: "prestations",
                schema: "transactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    origin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    status = table.Column<string>(type: "character varying(21)", maxLength: 21, nullable: false),
                    validation_deadline = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prestations", x => x.id);
                    table.CheckConstraint("ck_prestations_client_not_provider", "client_id <> provider_id");
                    table.CheckConstraint("ck_prestations_one_origin", "(order_id IS NOT NULL) <> (proposal_id IS NOT NULL)");
                    table.CheckConstraint("ck_prestations_origin", "origin IN ('Commande', 'Proposition')");
                    table.CheckConstraint("ck_prestations_status", "status IN ('EnAttenteDeValidation', 'Planifiee', 'EnCours', 'Terminee', 'Validee', 'Contestee', 'Revoquee')");
                });

            migrationBuilder.CreateTable(
                name: "status_history",
                schema: "transactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    object_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    object_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    previous_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    new_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_status_history", x => x.id);
                    table.CheckConstraint("ck_status_history_object_type", "object_type IN ('Commande', 'Prestation', 'Paiement', 'Livraison')");
                    table.CheckConstraint("ck_status_history_sequence", "sequence >= 1");
                });

            migrationBuilder.CreateTable(
                name: "order_lines",
                schema: "matching",
                columns: table => new
                {
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    designation = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    unit_price = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_lines", x => new { x.order_id, x.item_id });
                    table.CheckConstraint("ck_order_lines_quantity", "quantity >= 1");
                    table.CheckConstraint("ck_order_lines_unit_price", "unit_price >= 0");
                    table.ForeignKey(
                        name: "fk_order_lines_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "matching",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "evidence",
                schema: "transactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prestation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    link = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_evidence", x => x.id);
                    table.CheckConstraint("ck_evidence_file_or_link", "(file_id IS NOT NULL) <> (link IS NOT NULL)");
                    table.CheckConstraint("ck_evidence_type", "type IN ('Livrable', 'Photo', 'Document', 'Lien')");
                    table.ForeignKey(
                        name: "fk_evidence_prestations_prestation_id",
                        column: x => x.prestation_id,
                        principalSchema: "transactions",
                        principalTable: "prestations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "frozen_terms",
                schema: "transactions",
                columns: table => new
                {
                    prestation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    price = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    deposit = table.Column<long>(type: "bigint", nullable: true),
                    delay = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modality = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    place = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    handover_mode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    delivery_fee = table.Column<long>(type: "bigint", nullable: true),
                    commission_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_frozen_terms", x => x.prestation_id);
                    table.CheckConstraint("ck_frozen_terms_delivery_fee", "delivery_fee IS NULL OR delivery_fee >= 0");
                    table.CheckConstraint("ck_frozen_terms_deposit", "deposit IS NULL OR (deposit >= 0 AND deposit < price)");
                    table.CheckConstraint("ck_frozen_terms_price", "price >= 0");
                    table.ForeignKey(
                        name: "fk_frozen_terms_prestations_prestation_id",
                        column: x => x.prestation_id,
                        principalSchema: "transactions",
                        principalTable: "prestations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie', 'CommandeRefusee', 'CommandeExpiree', 'ConditionsValidees', 'ConditionsRefusees', 'PrestationDemarree', 'PrestationRevoquee')");

            migrationBuilder.CreateIndex(
                name: "ix_evidence_file_id",
                schema: "transactions",
                table: "evidence",
                column: "file_id");

            migrationBuilder.CreateIndex(
                name: "ix_evidence_prestation_id",
                schema: "transactions",
                table: "evidence",
                column: "prestation_id");

            migrationBuilder.CreateIndex(
                name: "ix_idempotency_records_user_id_key",
                schema: "platform",
                table: "idempotency_records",
                columns: new[] { "user_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_orders_client_id_status",
                schema: "matching",
                table: "orders",
                columns: new[] { "client_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_orders_provider_id_status",
                schema: "matching",
                table: "orders",
                columns: new[] { "provider_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_orders_reference",
                schema: "matching",
                table: "orders",
                column: "reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_orders_status_expires_at",
                schema: "matching",
                table: "orders",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_prestations_client_id_status",
                schema: "transactions",
                table: "prestations",
                columns: new[] { "client_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_prestations_order_id",
                schema: "transactions",
                table: "prestations",
                column: "order_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prestations_proposal_id",
                schema: "transactions",
                table: "prestations",
                column: "proposal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prestations_provider_id_status",
                schema: "transactions",
                table: "prestations",
                columns: new[] { "provider_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_prestations_reference",
                schema: "transactions",
                table: "prestations",
                column: "reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prestations_slot_id",
                schema: "transactions",
                table: "prestations",
                column: "slot_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_status_history_object_id_sequence",
                schema: "transactions",
                table: "status_history",
                columns: new[] { "object_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_status_history_object_type_object_id",
                schema: "transactions",
                table: "status_history",
                columns: new[] { "object_type", "object_id" });

            // Dictionary « HistoriqueStatut », AGENTS.md: never changed nor removed. A trigger holds whoever connects.
            migrationBuilder.Sql("""
                CREATE FUNCTION transactions.status_history_append_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'transactions.status_history is append-only: % is not allowed', TG_OP
                        USING ERRCODE = 'restrict_violation';
                END;
                $$;

                CREATE TRIGGER status_history_no_update_delete
                    BEFORE UPDATE OR DELETE ON transactions.status_history
                    FOR EACH ROW EXECUTE FUNCTION transactions.status_history_append_only();

                CREATE TRIGGER status_history_no_truncate
                    BEFORE TRUNCATE ON transactions.status_history
                    FOR EACH STATEMENT EXECUTE FUNCTION transactions.status_history_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS status_history_no_truncate ON transactions.status_history;
                DROP TRIGGER IF EXISTS status_history_no_update_delete ON transactions.status_history;
                DROP FUNCTION IF EXISTS transactions.status_history_append_only();
                """);


            migrationBuilder.DropTable(
                name: "evidence",
                schema: "transactions");

            migrationBuilder.DropTable(
                name: "frozen_terms",
                schema: "transactions");

            migrationBuilder.DropTable(
                name: "idempotency_records",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "order_lines",
                schema: "matching");

            migrationBuilder.DropTable(
                name: "status_history",
                schema: "transactions");

            migrationBuilder.DropTable(
                name: "prestations",
                schema: "transactions");

            migrationBuilder.DropTable(
                name: "orders",
                schema: "matching");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.DropSequence(
                name: "order_number",
                schema: "matching");

            migrationBuilder.DropSequence(
                name: "prestation_number",
                schema: "transactions");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie')");
        }
    }
}
