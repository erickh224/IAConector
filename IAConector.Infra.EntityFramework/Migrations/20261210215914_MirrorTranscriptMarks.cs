using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IAConector.Infra.EntityFramework.Migrations
{
    /// <inheritdoc />
    public partial class MirrorTranscriptMarks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "herdr_transcript_marks",
                schema: "api",
                columns: table => new
                {
                    terminal_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    transcript_file = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    mark = table.Column<long>(type: "bigint", nullable: false),
                    claim_from = table.Column<long>(type: "bigint", nullable: true),
                    claim_to = table.Column<long>(type: "bigint", nullable: true),
                    claimed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_herdr_transcript_marks", x => x.terminal_id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "herdr_transcript_marks",
                schema: "api");
        }
    }
}
