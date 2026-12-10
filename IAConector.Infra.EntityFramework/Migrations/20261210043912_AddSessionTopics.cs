using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IAConector.Infra.EntityFramework.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionTopics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "session_topics",
                schema: "api",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    chat_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    pane_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    thread_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    is_open = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_topics", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_session_topics_channel_chat_id_pane_id",
                schema: "api",
                table: "session_topics",
                columns: new[] { "channel", "chat_id", "pane_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_session_topics_channel_chat_id_thread_id",
                schema: "api",
                table: "session_topics",
                columns: new[] { "channel", "chat_id", "thread_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "session_topics",
                schema: "api");
        }
    }
}
