using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOffersSlotsAndNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "notifications",
                schema: "notifications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(21)", maxLength: 21, nullable: false),
                    template_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    content = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    prestation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    read = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notifications", x => x.id);
                    table.CheckConstraint("ck_notifications_channel", "channel IN ('Push', 'Email', 'InApp')");
                    table.CheckConstraint("ck_notifications_status", "status IN ('EnAttente', 'Envoye', 'Echec')");
                    table.CheckConstraint("ck_notifications_type", "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie')");
                });

            migrationBuilder.CreateTable(
                name: "offers",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    modality = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    pricing_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    price_amount = table.Column<long>(type: "bigint", nullable: true),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    delivery_fee_amount = table.Column<long>(type: "bigint", nullable: true),
                    handover_modes = table.Column<string[]>(type: "text[]", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rejection_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_offers", x => x.id);
                    table.CheckConstraint("ck_offers_delivery_fee", "delivery_fee_amount IS NULL OR delivery_fee_amount >= 0");
                    table.CheckConstraint("ck_offers_modality", "modality IN ('ADistance', 'ADomicile', 'EnLocal')");
                    table.CheckConstraint("ck_offers_price", "price_amount IS NULL OR price_amount > 0");
                    table.CheckConstraint("ck_offers_price_mode", "(pricing_mode = 'SurDevis') = (price_amount IS NULL)");
                    table.CheckConstraint("ck_offers_pricing_mode", "pricing_mode IN ('Fixe', 'Horaire', 'SurDevis')");
                    table.CheckConstraint("ck_offers_status", "status IN ('Brouillon', 'EnVerification', 'Publiee', 'Desactivee')");
                    table.CheckConstraint("ck_offers_type", "type IN ('Service', 'Bien')");
                    table.ForeignKey(
                        name: "fk_offers_categories_category_id",
                        column: x => x.category_id,
                        principalSchema: "catalog",
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "slots",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_slots", x => x.id);
                    table.CheckConstraint("ck_slots_range", "ends_at > starts_at");
                    table.CheckConstraint("ck_slots_state", "state IN ('Libre', 'Reserve')");
                });

            migrationBuilder.CreateTable(
                name: "offer_attribute_values",
                schema: "catalog",
                columns: table => new
                {
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    definition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    value = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_offer_attribute_values", x => new { x.offer_id, x.definition_id });
                    table.ForeignKey(
                        name: "fk_offer_attribute_values_attribute_definitions_definition_id",
                        column: x => x.definition_id,
                        principalSchema: "catalog",
                        principalTable: "attribute_definitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_offer_attribute_values_offers_offer_id",
                        column: x => x.offer_id,
                        principalSchema: "catalog",
                        principalTable: "offers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "offer_items",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    designation = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    price = table.Column<long>(type: "bigint", nullable: false),
                    available = table.Column<bool>(type: "boolean", nullable: false),
                    photo_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_offer_items", x => x.id);
                    table.CheckConstraint("ck_offer_items_price", "price > 0");
                    table.ForeignKey(
                        name: "fk_offer_items_offers_offer_id",
                        column: x => x.offer_id,
                        principalSchema: "catalog",
                        principalTable: "offers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_recipient_id_read",
                schema: "notifications",
                table: "notifications",
                columns: new[] { "recipient_id", "read" });

            migrationBuilder.CreateIndex(
                name: "ix_offer_attribute_values_definition_id",
                schema: "catalog",
                table: "offer_attribute_values",
                column: "definition_id");

            migrationBuilder.CreateIndex(
                name: "ix_offer_items_offer_id",
                schema: "catalog",
                table: "offer_items",
                column: "offer_id");

            migrationBuilder.CreateIndex(
                name: "ix_offers_category_id",
                schema: "catalog",
                table: "offers",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_offers_provider_id_status",
                schema: "catalog",
                table: "offers",
                columns: new[] { "provider_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_offers_status_category_id",
                schema: "catalog",
                table: "offers",
                columns: new[] { "status", "category_id" });

            migrationBuilder.CreateIndex(
                name: "ix_slots_provider_id_starts_at",
                schema: "catalog",
                table: "slots",
                columns: new[] { "provider_id", "starts_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notifications",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "offer_attribute_values",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "offer_items",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "slots",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "offers",
                schema: "catalog");
        }
    }
}
