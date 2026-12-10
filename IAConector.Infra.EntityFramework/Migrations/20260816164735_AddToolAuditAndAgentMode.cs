using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IAConector.Infra.EntityFramework.Migrations
{
    /// <inheritdoc />
    public partial class AddToolAuditAndAgentMode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agent_mode_states",
                schema: "api",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    conversation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    claude_session_id = table.Column<string>(type: "text", nullable: true),
                    last_activity_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_mode_states", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tool_execution_audits",
                schema: "api",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    conversation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    sender_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    tool_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    arguments_summary = table.Column<string>(type: "text", nullable: true),
                    policy_decision = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_error = table.Column<bool>(type: "boolean", nullable: false),
                    result_summary = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tool_execution_audits", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agent_mode_states_channel_conversation_id",
                schema: "api",
                table: "agent_mode_states",
                columns: new[] { "channel", "conversation_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tool_execution_audits_channel_conversation_id_created_at",
                schema: "api",
                table: "tool_execution_audits",
                columns: new[] { "channel", "conversation_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_tool_execution_audits_created_at",
                schema: "api",
                table: "tool_execution_audits",
                column: "created_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agent_mode_states",
                schema: "api");

            migrationBuilder.DropTable(
                name: "tool_execution_audits",
                schema: "api");
        }
    }
}
