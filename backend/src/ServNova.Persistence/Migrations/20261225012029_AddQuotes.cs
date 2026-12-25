using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddQuotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_payments_prestation_id_nature_beneficiary_id",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_nature",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.AddColumn<Guid>(
                name: "quote_id",
                schema: "payments",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "proposal_quote_lines",
                schema: "matching",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    position = table.Column<int>(type: "integer", nullable: false),
                    designation = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    unit_price = table.Column<long>(type: "bigint", nullable: false),
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_proposal_quote_lines", x => x.id);
                    table.CheckConstraint("ck_proposal_quote_lines_quantity", "quantity BETWEEN 1 AND 999");
                    table.CheckConstraint("ck_proposal_quote_lines_unit_price", "unit_price > 0");
                    table.ForeignKey(
                        name: "fk_proposal_quote_lines_proposals_proposal_id",
                        column: x => x.proposal_id,
                        principalSchema: "matching",
                        principalTable: "proposals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quote_lines",
                schema: "transactions",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    position = table.Column<int>(type: "integer", nullable: false),
                    designation = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    unit_price = table.Column<long>(type: "bigint", nullable: false),
                    prestation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_lines", x => x.id);
                    table.CheckConstraint("ck_quote_lines_quantity", "quantity BETWEEN 1 AND 999");
                    table.CheckConstraint("ck_quote_lines_unit_price", "unit_price > 0");
                    table.ForeignKey(
                        name: "fk_quote_lines_prestations_prestation_id",
                        column: x => x.prestation_id,
                        principalSchema: "transactions",
                        principalTable: "prestations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "supplementary_quotes",
                schema: "transactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prestation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    refusal_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplementary_quotes", x => x.id);
                    table.CheckConstraint("ck_supplementary_quotes_decided", "(status = 'EnAttente') = (decided_at IS NULL)");
                    table.CheckConstraint("ck_supplementary_quotes_status", "status IN ('EnAttente', 'Accepte', 'Refuse', 'Retire', 'Caduc')");
                    table.ForeignKey(
                        name: "fk_supplementary_quotes_prestations_prestation_id",
                        column: x => x.prestation_id,
                        principalSchema: "transactions",
                        principalTable: "prestations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplementary_quote_lines",
                schema: "transactions",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    position = table.Column<int>(type: "integer", nullable: false),
                    designation = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    unit_price = table.Column<long>(type: "bigint", nullable: false),
                    supplementary_quote_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplementary_quote_lines", x => x.id);
                    table.CheckConstraint("ck_supplementary_quote_lines_quantity", "quantity BETWEEN 1 AND 999");
                    table.CheckConstraint("ck_supplementary_quote_lines_unit_price", "unit_price > 0");
                    table.ForeignKey(
                        name: "fk_supplementary_quote_lines_supplementary_quotes_supplementar~",
                        column: x => x.supplementary_quote_id,
                        principalSchema: "transactions",
                        principalTable: "supplementary_quotes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_payments_prestation_id_nature_beneficiary_id",
                schema: "payments",
                table: "payments",
                columns: new[] { "prestation_id", "nature", "beneficiary_id" },
                unique: true,
                filter: "nature <> 'Complement'");

            migrationBuilder.CreateIndex(
                name: "ix_payments_quote_id",
                schema: "payments",
                table: "payments",
                column: "quote_id",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_nature",
                schema: "payments",
                table: "payments",
                sql: "nature IN ('Acompte', 'Solde', 'FraisLivraison', 'Complement')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_quote",
                schema: "payments",
                table: "payments",
                sql: "(nature = 'Complement') = (quote_id IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie', 'CommandeRefusee', 'CommandeExpiree', 'ConditionsValidees', 'ConditionsRefusees', 'PrestationDemarree', 'PrestationRevoquee', 'PaiementAttendu', 'PaiementDeclare', 'PaiementConfirme', 'PaiementNonRecu', 'CommissionDue', 'CommissionReglee', 'MandatApprouve', 'MandatRefuse', 'PrelevementEchoue', 'RepriseProposee', 'EvaluationRecue', 'LivraisonDisponible', 'LivraisonPriseEnCharge', 'LivraisonRamassee', 'LivraisonConfirmee', 'LivraisonExpiree', 'LivraisonAnnulee', 'DevisRecu', 'DevisAccepte', 'DevisRefuse')");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_quote_lines_proposal_id",
                schema: "matching",
                table: "proposal_quote_lines",
                column: "proposal_id");

            migrationBuilder.CreateIndex(
                name: "ix_quote_lines_prestation_id",
                schema: "transactions",
                table: "quote_lines",
                column: "prestation_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplementary_quote_lines_supplementary_quote_id",
                schema: "transactions",
                table: "supplementary_quote_lines",
                column: "supplementary_quote_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplementary_quotes_prestation_id",
                schema: "transactions",
                table: "supplementary_quotes",
                column: "prestation_id");

            migrationBuilder.CreateIndex(
                name: "ux_supplementary_quotes_one_pending",
                schema: "transactions",
                table: "supplementary_quotes",
                column: "prestation_id",
                unique: true,
                filter: "status = 'EnAttente'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "proposal_quote_lines",
                schema: "matching");

            migrationBuilder.DropTable(
                name: "quote_lines",
                schema: "transactions");

            migrationBuilder.DropTable(
                name: "supplementary_quote_lines",
                schema: "transactions");

            migrationBuilder.DropTable(
                name: "supplementary_quotes",
                schema: "transactions");

            migrationBuilder.DropIndex(
                name: "ix_payments_prestation_id_nature_beneficiary_id",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "ix_payments_quote_id",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_nature",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_quote",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "quote_id",
                schema: "payments",
                table: "payments");

            migrationBuilder.CreateIndex(
                name: "ix_payments_prestation_id_nature_beneficiary_id",
                schema: "payments",
                table: "payments",
                columns: new[] { "prestation_id", "nature", "beneficiary_id" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_nature",
                schema: "payments",
                table: "payments",
                sql: "nature IN ('Acompte', 'Solde', 'FraisLivraison')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_type",
                schema: "notifications",
                table: "notifications",
                sql: "type IN ('NouvelleDemande', 'NouvelleProposition', 'PropositionRetenue', 'PropositionNonRetenue', 'CommandeRecue', 'CommandeAcceptee', 'FondsReserves', 'PrestationTerminee', 'PrestationConfirmee', 'LitigeOuvert', 'LitigeDecide', 'NouveauMessage', 'ProfilVerifie', 'CommandeRefusee', 'CommandeExpiree', 'ConditionsValidees', 'ConditionsRefusees', 'PrestationDemarree', 'PrestationRevoquee', 'PaiementAttendu', 'PaiementDeclare', 'PaiementConfirme', 'PaiementNonRecu', 'CommissionDue', 'CommissionReglee', 'MandatApprouve', 'MandatRefuse', 'PrelevementEchoue', 'RepriseProposee', 'EvaluationRecue', 'LivraisonDisponible', 'LivraisonPriseEnCharge', 'LivraisonRamassee', 'LivraisonConfirmee', 'LivraisonExpiree', 'LivraisonAnnulee')");
        }
    }
}
