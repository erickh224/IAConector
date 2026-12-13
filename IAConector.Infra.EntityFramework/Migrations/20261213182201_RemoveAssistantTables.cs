using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IAConector.Infra.EntityFramework.Migrations
{
    /// <inheritdoc />
    public partial class RemoveAssistantTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agent_messages");

            migrationBuilder.DropTable(
                name: "agent_mode_states");

            migrationBuilder.DropTable(
                name: "chat_interactions");

            migrationBuilder.DropTable(
                name: "mcp_server_configs");

            migrationBuilder.DropTable(
                name: "tool_execution_audits");

            migrationBuilder.DropTable(
                name: "agent_sessions");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agent_mode_states",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    channel = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    claude_session_id = table.Column<string>(type: "TEXT", nullable: true),
                    conversation_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    last_activity_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_mode_states", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "agent_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    channel = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    closed_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    closed_reason = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    conversation_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    last_activity_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    message_count = table.Column<int>(type: "INTEGER", nullable: false),
                    model = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    principal_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    total_cache_read_tokens = table.Column<int>(type: "INTEGER", nullable: false),
                    total_input_tokens = table.Column<int>(type: "INTEGER", nullable: false),
                    total_output_tokens = table.Column<int>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_sessions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chat_interactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    access_outcome = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    attachment_mime = table.Column<string>(type: "TEXT", nullable: true),
                    authorized = table.Column<bool>(type: "INTEGER", nullable: false),
                    channel = table.Column<string>(type: "TEXT", nullable: false),
                    claude_model = table.Column<string>(type: "TEXT", nullable: true),
                    conversation_id = table.Column<string>(type: "TEXT", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    error_message = table.Column<string>(type: "TEXT", nullable: true),
                    extracted_text_length = table.Column<int>(type: "INTEGER", nullable: true),
                    inbound_text = table.Column<string>(type: "TEXT", nullable: true),
                    outbound_text = table.Column<string>(type: "TEXT", nullable: true),
                    principal_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    sender_id = table.Column<string>(type: "TEXT", nullable: false),
                    sender_role = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    status = table.Column<string>(type: "TEXT", nullable: false),
                    tokens_input = table.Column<int>(type: "INTEGER", nullable: true),
                    tokens_output = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_interactions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "mcp_server_configs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    access_token_expires_at_utc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    auth_failed_at_utc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    auth_kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    needs_reconnect = table.Column<bool>(type: "INTEGER", nullable: false),
                    o_auth_authorization_endpoint = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    o_auth_client_id = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    o_auth_token_endpoint = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    protected_authorization_token = table.Column<string>(type: "TEXT", nullable: true),
                    protected_o_auth_client_secret = table.Column<string>(type: "TEXT", nullable: true),
                    protected_refresh_token = table.Column<string>(type: "TEXT", nullable: true),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    url = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mcp_server_configs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tool_execution_audits",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    arguments_summary = table.Column<string>(type: "TEXT", nullable: true),
                    channel = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    conversation_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    is_error = table.Column<bool>(type: "INTEGER", nullable: false),
                    outcome = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    policy_decision = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    result_summary = table.Column<string>(type: "TEXT", nullable: true),
                    sender_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    tool_name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tool_execution_audits", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "agent_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    session_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    input_tokens = table.Column<int>(type: "INTEGER", nullable: true),
                    output_tokens = table.Column<int>(type: "INTEGER", nullable: true),
                    raw_content_json = table.Column<string>(type: "TEXT", nullable: true),
                    role = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    stop_reason = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    text = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_messages", x => x.id);
                    table.ForeignKey(
                        name: "fk_agent_messages_agent_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "agent_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agent_messages_session_id_sequence",
                table: "agent_messages",
                columns: new[] { "session_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_agent_mode_states_channel_conversation_id",
                table: "agent_mode_states",
                columns: new[] { "channel", "conversation_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_agent_sessions_channel_conversation_id_status",
                table: "agent_sessions",
                columns: new[] { "channel", "conversation_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_sessions_principal_id",
                table: "agent_sessions",
                column: "principal_id");

            migrationBuilder.CreateIndex(
                name: "ix_chat_interactions_channel_sender_id",
                table: "chat_interactions",
                columns: new[] { "channel", "sender_id" });

            migrationBuilder.CreateIndex(
                name: "ix_chat_interactions_created_at",
                table: "chat_interactions",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_mcp_server_configs_name",
                table: "mcp_server_configs",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tool_execution_audits_channel_conversation_id_created_at",
                table: "tool_execution_audits",
                columns: new[] { "channel", "conversation_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_tool_execution_audits_created_at",
                table: "tool_execution_audits",
                column: "created_at");
        }
    }
}
