using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IAConector.Infra.EntityFramework.Migrations
{
    /// <inheritdoc />
    public partial class PersistHerdrDelegations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "herdr_delegations",
                schema: "api",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    terminal_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    pane_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    session_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    instruction = table.Column<string>(type: "text", nullable: false),
                    channel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    conversation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    user_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    direct = table.Column<bool>(type: "boolean", nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    resumed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    sent_seq = table.Column<long>(type: "bigint", nullable: false),
                    saw_activity = table.Column<bool>(type: "boolean", nullable: false),
                    transcript_file = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    transcript_mark = table.Column<long>(type: "bigint", nullable: false),
                    prompt_version = table.Column<int>(type: "integer", nullable: false),
                    permission_signature = table.Column<string>(type: "text", nullable: true),
                    permission_choices_json = table.Column<string>(type: "text", nullable: true),
                    pending_notice = table.Column<string>(type: "text", nullable: true),
                    delivery_attempts = table.Column<int>(type: "integer", nullable: false),
                    ended_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_herdr_delegations", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_herdr_delegations_ended_at",
                schema: "api",
                table: "herdr_delegations",
                column: "ended_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "herdr_delegations",
                schema: "api");
        }
    }
}
