using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IAConector.Infra.EntityFramework.Migrations
{
    /// <inheritdoc />
    public partial class TrackSessionTopicState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "state",
                schema: "api",
                table: "session_topics",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Open");

            migrationBuilder.AddColumn<bool>(
                name: "recreated_after_deletion",
                schema: "api",
                table: "session_topics",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE api.session_topics SET state = CASE WHEN is_open THEN 'Open' ELSE 'Closed' END;");

            migrationBuilder.DropColumn(
                name: "is_open",
                schema: "api",
                table: "session_topics");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_open",
                schema: "api",
                table: "session_topics",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.Sql("UPDATE api.session_topics SET is_open = (state = 'Open');");

            migrationBuilder.DropColumn(
                name: "state",
                schema: "api",
                table: "session_topics");

            migrationBuilder.DropColumn(
                name: "recreated_after_deletion",
                schema: "api",
                table: "session_topics");
        }
    }
}
