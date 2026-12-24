using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServNova.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMessages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "messages",
                schema: "transactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prestation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_messages", x => x.id);
                    table.ForeignKey(
                        name: "fk_messages_prestations_prestation_id",
                        column: x => x.prestation_id,
                        principalSchema: "transactions",
                        principalTable: "prestations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_messages_prestation_id_id",
                schema: "transactions",
                table: "messages",
                columns: new[] { "prestation_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_messages_unread",
                schema: "transactions",
                table: "messages",
                columns: new[] { "prestation_id", "author_id" },
                filter: "read_at IS NULL");

            // D89: a message is evidence. Whoever connects, only read_at (with modified_at) can be set, and only once.
            migrationBuilder.Sql("""
                CREATE FUNCTION transactions.messages_keep() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'UPDATE' THEN
                        IF OLD.read_at IS NULL AND NEW.read_at IS NOT NULL
                            AND ROW(NEW.id, NEW.prestation_id, NEW.author_id, NEW.text, NEW.created_at)
                                IS NOT DISTINCT FROM ROW(OLD.id, OLD.prestation_id, OLD.author_id, OLD.text, OLD.created_at) THEN
                            RETURN NEW;
                        END IF;
                    END IF;
                    RAISE EXCEPTION 'transactions.messages keeps every message as sent: % is not allowed', TG_OP
                        USING ERRCODE = 'restrict_violation';
                END;
                $$;

                CREATE TRIGGER messages_no_change_delete
                    BEFORE UPDATE OR DELETE ON transactions.messages
                    FOR EACH ROW EXECUTE FUNCTION transactions.messages_keep();

                CREATE TRIGGER messages_no_truncate
                    BEFORE TRUNCATE ON transactions.messages
                    FOR EACH STATEMENT EXECUTE FUNCTION transactions.messages_keep();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "messages",
                schema: "transactions");
            migrationBuilder.Sql("DROP FUNCTION transactions.messages_keep();");
        }
    }
}
