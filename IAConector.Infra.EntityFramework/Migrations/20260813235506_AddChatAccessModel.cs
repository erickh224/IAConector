using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IAConector.Infra.EntityFramework.Migrations
{
    /// <inheritdoc />
    public partial class AddChatAccessModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "access_outcome",
                schema: "api",
                table: "chat_interactions",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "authorized",
                schema: "api",
                table: "chat_interactions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "principal_id",
                schema: "api",
                table: "chat_interactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sender_role",
                schema: "api",
                table: "chat_interactions",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "chat_conversations",
                schema: "api",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    external_conversation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    minimum_role = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_seen_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_conversations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chat_principals",
                schema: "api",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    role = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    is_system_managed = table.Column<bool>(type: "boolean", nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    approved_by = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    approved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_principals", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chat_identities",
                schema: "api",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    external_user_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    principal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_seen_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    message_count = table.Column<int>(type: "integer", nullable: false),
                    last_denied_outcome = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    last_denied_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_identities", x => x.id);
                    table.ForeignKey(
                        name: "fk_chat_identities_chat_principals_principal_id",
                        column: x => x.principal_id,
                        principalSchema: "api",
                        principalTable: "chat_principals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_chat_interactions_channel_sender_id",
                schema: "api",
                table: "chat_interactions",
                columns: new[] { "channel", "sender_id" });

            migrationBuilder.CreateIndex(
                name: "ix_chat_interactions_created_at",
                schema: "api",
                table: "chat_interactions",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_chat_conversations_channel_external_conversation_id",
                schema: "api",
                table: "chat_conversations",
                columns: new[] { "channel", "external_conversation_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chat_conversations_status",
                schema: "api",
                table: "chat_conversations",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_chat_identities_channel_external_user_id",
                schema: "api",
                table: "chat_identities",
                columns: new[] { "channel", "external_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chat_identities_principal_id",
                schema: "api",
                table: "chat_identities",
                column: "principal_id");

            migrationBuilder.CreateIndex(
                name: "ix_chat_identities_status",
                schema: "api",
                table: "chat_identities",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_chat_principals_role",
                schema: "api",
                table: "chat_principals",
                column: "role");

            migrationBuilder.CreateIndex(
                name: "ix_chat_principals_status",
                schema: "api",
                table: "chat_principals",
                column: "status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "chat_conversations",
                schema: "api");

            migrationBuilder.DropTable(
                name: "chat_identities",
                schema: "api");

            migrationBuilder.DropTable(
                name: "chat_principals",
                schema: "api");

            migrationBuilder.DropIndex(
                name: "ix_chat_interactions_channel_sender_id",
                schema: "api",
                table: "chat_interactions");

            migrationBuilder.DropIndex(
                name: "ix_chat_interactions_created_at",
                schema: "api",
                table: "chat_interactions");

            migrationBuilder.DropColumn(
                name: "access_outcome",
                schema: "api",
                table: "chat_interactions");

            migrationBuilder.DropColumn(
                name: "authorized",
                schema: "api",
                table: "chat_interactions");

            migrationBuilder.DropColumn(
                name: "principal_id",
                schema: "api",
                table: "chat_interactions");

            migrationBuilder.DropColumn(
                name: "sender_role",
                schema: "api",
                table: "chat_interactions");
        }
    }
}
