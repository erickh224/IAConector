using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IAConector.Infra.EntityFramework.Migrations
{
    /// <inheritdoc />
    public partial class InitialSqlite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agent_jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    channel = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    conversation_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    sender_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    payload_json = table.Column<string>(type: "TEXT", nullable: false),
                    status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    max_attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    locked_by = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    locked_until = table.Column<DateTime>(type: "TEXT", nullable: true),
                    error = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    started_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    completed_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_jobs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "agent_mode_states",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    channel = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    conversation_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    claude_session_id = table.Column<string>(type: "TEXT", nullable: true),
                    last_activity_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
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
                    conversation_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    principal_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    model = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    message_count = table.Column<int>(type: "INTEGER", nullable: false),
                    total_input_tokens = table.Column<int>(type: "INTEGER", nullable: false),
                    total_output_tokens = table.Column<int>(type: "INTEGER", nullable: false),
                    total_cache_read_tokens = table.Column<int>(type: "INTEGER", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    last_activity_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    closed_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    closed_reason = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_sessions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chat_conversations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    channel = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    external_conversation_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    minimum_role = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    last_seen_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_conversations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chat_interactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    channel = table.Column<string>(type: "TEXT", nullable: false),
                    conversation_id = table.Column<string>(type: "TEXT", nullable: false),
                    sender_id = table.Column<string>(type: "TEXT", nullable: false),
                    inbound_text = table.Column<string>(type: "TEXT", nullable: true),
                    attachment_mime = table.Column<string>(type: "TEXT", nullable: true),
                    extracted_text_length = table.Column<int>(type: "INTEGER", nullable: true),
                    outbound_text = table.Column<string>(type: "TEXT", nullable: true),
                    claude_model = table.Column<string>(type: "TEXT", nullable: true),
                    tokens_input = table.Column<int>(type: "INTEGER", nullable: true),
                    tokens_output = table.Column<int>(type: "INTEGER", nullable: true),
                    status = table.Column<string>(type: "TEXT", nullable: false),
                    error_message = table.Column<string>(type: "TEXT", nullable: true),
                    authorized = table.Column<bool>(type: "INTEGER", nullable: false),
                    access_outcome = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    sender_role = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    principal_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_interactions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chat_principals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    display_name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    role = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    status = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    is_system_managed = table.Column<bool>(type: "INTEGER", nullable: false),
                    notes = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    approved_by = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    approved_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_principals", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "data_log",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    trace_identifier = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    message = table.Column<string>(type: "TEXT", nullable: true),
                    inner_exception = table.Column<string>(type: "TEXT", nullable: true),
                    stack_trace = table.Column<string>(type: "TEXT", nullable: true),
                    source = table.Column<string>(type: "TEXT", nullable: true),
                    entity = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    date_occurrence = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_data_log", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "herdr_delegations",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    terminal_id = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    pane_id = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    session_name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    number = table.Column<int>(type: "INTEGER", nullable: false),
                    instruction = table.Column<string>(type: "TEXT", nullable: false),
                    channel = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    conversation_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    user_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    reply_to_message_id = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    state = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    direct = table.Column<bool>(type: "INTEGER", nullable: false),
                    sent_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    resumed_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    sent_seq = table.Column<long>(type: "INTEGER", nullable: false),
                    saw_activity = table.Column<bool>(type: "INTEGER", nullable: false),
                    transcript_file = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                    transcript_mark = table.Column<long>(type: "INTEGER", nullable: false),
                    prompt_version = table.Column<int>(type: "INTEGER", nullable: false),
                    permission_signature = table.Column<string>(type: "TEXT", nullable: true),
                    permission_choices_json = table.Column<string>(type: "TEXT", nullable: true),
                    pending_notice = table.Column<string>(type: "TEXT", nullable: true),
                    delivery_attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    ended_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_herdr_delegations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "herdr_transcript_marks",
                columns: table => new
                {
                    terminal_id = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    transcript_file = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                    mark = table.Column<long>(type: "INTEGER", nullable: false),
                    claim_from = table.Column<long>(type: "INTEGER", nullable: true),
                    claim_to = table.Column<long>(type: "INTEGER", nullable: true),
                    claimed_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_herdr_transcript_marks", x => x.terminal_id);
                });

            migrationBuilder.CreateTable(
                name: "mcp_server_configs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    url = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    protected_authorization_token = table.Column<string>(type: "TEXT", nullable: true),
                    auth_kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    protected_refresh_token = table.Column<string>(type: "TEXT", nullable: true),
                    access_token_expires_at_utc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    o_auth_client_id = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    protected_o_auth_client_secret = table.Column<string>(type: "TEXT", nullable: true),
                    o_auth_authorization_endpoint = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    o_auth_token_endpoint = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    needs_reconnect = table.Column<bool>(type: "INTEGER", nullable: false),
                    auth_failed_at_utc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mcp_server_configs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "session_topics",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    channel = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    chat_id = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    pane_id = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    terminal_id = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    thread_id = table.Column<long>(type: "INTEGER", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    state = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    recreated_after_deletion = table.Column<bool>(type: "INTEGER", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_topics", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tool_execution_audits",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    channel = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    conversation_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    sender_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    tool_name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    arguments_summary = table.Column<string>(type: "TEXT", nullable: true),
                    policy_decision = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    outcome = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    is_error = table.Column<bool>(type: "INTEGER", nullable: false),
                    result_summary = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tool_execution_audits", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    email = table.Column<string>(type: "TEXT", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    creator_user_id = table.Column<int>(type: "INTEGER", nullable: true),
                    last_modified_user_id = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "agent_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    session_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    role = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    text = table.Column<string>(type: "TEXT", nullable: true),
                    raw_content_json = table.Column<string>(type: "TEXT", nullable: true),
                    input_tokens = table.Column<int>(type: "INTEGER", nullable: true),
                    output_tokens = table.Column<int>(type: "INTEGER", nullable: true),
                    stop_reason = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false)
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

            migrationBuilder.CreateTable(
                name: "chat_identities",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    channel = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    external_user_id = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    display_name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    status = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    principal_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    last_seen_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    message_count = table.Column<int>(type: "INTEGER", nullable: false),
                    last_denied_outcome = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    last_denied_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_identities", x => x.id);
                    table.ForeignKey(
                        name: "fk_chat_identities_chat_principals_principal_id",
                        column: x => x.principal_id,
                        principalTable: "chat_principals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agent_jobs_status_created_at",
                table: "agent_jobs",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_jobs_status_locked_until",
                table: "agent_jobs",
                columns: new[] { "status", "locked_until" });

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
                name: "ix_chat_conversations_channel_external_conversation_id",
                table: "chat_conversations",
                columns: new[] { "channel", "external_conversation_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chat_conversations_status",
                table: "chat_conversations",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_chat_identities_channel_external_user_id",
                table: "chat_identities",
                columns: new[] { "channel", "external_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chat_identities_principal_id",
                table: "chat_identities",
                column: "principal_id");

            migrationBuilder.CreateIndex(
                name: "ix_chat_identities_status",
                table: "chat_identities",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_chat_interactions_channel_sender_id",
                table: "chat_interactions",
                columns: new[] { "channel", "sender_id" });

            migrationBuilder.CreateIndex(
                name: "ix_chat_interactions_created_at",
                table: "chat_interactions",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_chat_principals_role",
                table: "chat_principals",
                column: "role");

            migrationBuilder.CreateIndex(
                name: "ix_chat_principals_status",
                table: "chat_principals",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_herdr_delegations_ended_at",
                table: "herdr_delegations",
                column: "ended_at");

            migrationBuilder.CreateIndex(
                name: "ix_mcp_server_configs_name",
                table: "mcp_server_configs",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_session_topics_channel_chat_id_pane_id",
                table: "session_topics",
                columns: new[] { "channel", "chat_id", "pane_id" });

            migrationBuilder.CreateIndex(
                name: "ix_session_topics_channel_chat_id_terminal_id",
                table: "session_topics",
                columns: new[] { "channel", "chat_id", "terminal_id" },
                unique: true,
                filter: "terminal_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_session_topics_channel_chat_id_thread_id",
                table: "session_topics",
                columns: new[] { "channel", "chat_id", "thread_id" });

            migrationBuilder.CreateIndex(
                name: "ix_tool_execution_audits_channel_conversation_id_created_at",
                table: "tool_execution_audits",
                columns: new[] { "channel", "conversation_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_tool_execution_audits_created_at",
                table: "tool_execution_audits",
                column: "created_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agent_jobs");

            migrationBuilder.DropTable(
                name: "agent_messages");

            migrationBuilder.DropTable(
                name: "agent_mode_states");

            migrationBuilder.DropTable(
                name: "chat_conversations");

            migrationBuilder.DropTable(
                name: "chat_identities");

            migrationBuilder.DropTable(
                name: "chat_interactions");

            migrationBuilder.DropTable(
                name: "data_log");

            migrationBuilder.DropTable(
                name: "herdr_delegations");

            migrationBuilder.DropTable(
                name: "herdr_transcript_marks");

            migrationBuilder.DropTable(
                name: "mcp_server_configs");

            migrationBuilder.DropTable(
                name: "session_topics");

            migrationBuilder.DropTable(
                name: "tool_execution_audits");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "agent_sessions");

            migrationBuilder.DropTable(
                name: "chat_principals");
        }
    }
}
