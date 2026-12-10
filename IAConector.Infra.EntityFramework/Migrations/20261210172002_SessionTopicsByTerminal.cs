using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IAConector.Infra.EntityFramework.Migrations
{
    /// <inheritdoc />
    public partial class SessionTopicsByTerminal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_session_topics_channel_chat_id_pane_id",
                schema: "api",
                table: "session_topics");

            migrationBuilder.AddColumn<string>(
                name: "terminal_id",
                schema: "api",
                table: "session_topics",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_session_topics_channel_chat_id_pane_id",
                schema: "api",
                table: "session_topics",
                columns: new[] { "channel", "chat_id", "pane_id" });

            migrationBuilder.CreateIndex(
                name: "ix_session_topics_channel_chat_id_terminal_id",
                schema: "api",
                table: "session_topics",
                columns: new[] { "channel", "chat_id", "terminal_id" },
                unique: true,
                filter: "terminal_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_session_topics_channel_chat_id_pane_id",
                schema: "api",
                table: "session_topics");

            migrationBuilder.DropIndex(
                name: "ix_session_topics_channel_chat_id_terminal_id",
                schema: "api",
                table: "session_topics");

            migrationBuilder.DropColumn(
                name: "terminal_id",
                schema: "api",
                table: "session_topics");

            migrationBuilder.CreateIndex(
                name: "ix_session_topics_channel_chat_id_pane_id",
                schema: "api",
                table: "session_topics",
                columns: new[] { "channel", "chat_id", "pane_id" },
                unique: true);
        }
    }
}
