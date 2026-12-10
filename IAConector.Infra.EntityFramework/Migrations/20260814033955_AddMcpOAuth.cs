using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IAConector.Infra.EntityFramework.Migrations
{
    /// <inheritdoc />
    public partial class AddMcpOAuth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "access_token_expires_at_utc",
                schema: "api",
                table: "mcp_server_configs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "auth_kind",
                schema: "api",
                table: "mcp_server_configs",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "static");

            migrationBuilder.AddColumn<string>(
                name: "o_auth_authorization_endpoint",
                schema: "api",
                table: "mcp_server_configs",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "o_auth_client_id",
                schema: "api",
                table: "mcp_server_configs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "o_auth_token_endpoint",
                schema: "api",
                table: "mcp_server_configs",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "protected_o_auth_client_secret",
                schema: "api",
                table: "mcp_server_configs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "protected_refresh_token",
                schema: "api",
                table: "mcp_server_configs",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "access_token_expires_at_utc",
                schema: "api",
                table: "mcp_server_configs");

            migrationBuilder.DropColumn(
                name: "auth_kind",
                schema: "api",
                table: "mcp_server_configs");

            migrationBuilder.DropColumn(
                name: "o_auth_authorization_endpoint",
                schema: "api",
                table: "mcp_server_configs");

            migrationBuilder.DropColumn(
                name: "o_auth_client_id",
                schema: "api",
                table: "mcp_server_configs");

            migrationBuilder.DropColumn(
                name: "o_auth_token_endpoint",
                schema: "api",
                table: "mcp_server_configs");

            migrationBuilder.DropColumn(
                name: "protected_o_auth_client_secret",
                schema: "api",
                table: "mcp_server_configs");

            migrationBuilder.DropColumn(
                name: "protected_refresh_token",
                schema: "api",
                table: "mcp_server_configs");
        }
    }
}
