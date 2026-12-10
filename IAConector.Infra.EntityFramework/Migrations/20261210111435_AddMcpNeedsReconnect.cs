using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IAConector.Infra.EntityFramework.Migrations
{
    /// <inheritdoc />
    public partial class AddMcpNeedsReconnect : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "auth_failed_at_utc",
                schema: "api",
                table: "mcp_server_configs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "needs_reconnect",
                schema: "api",
                table: "mcp_server_configs",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "auth_failed_at_utc",
                schema: "api",
                table: "mcp_server_configs");

            migrationBuilder.DropColumn(
                name: "needs_reconnect",
                schema: "api",
                table: "mcp_server_configs");
        }
    }
}
