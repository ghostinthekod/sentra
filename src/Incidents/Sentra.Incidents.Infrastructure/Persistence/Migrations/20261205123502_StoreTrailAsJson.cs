using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Sentra.Incidents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StoreTrailAsJson : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "incident_tool_calls",
                schema: "incidents");

            migrationBuilder.AddColumn<string>(
                name: "trail",
                schema: "incidents",
                table: "incidents",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "trail",
                schema: "incidents",
                table: "incidents");

            migrationBuilder.CreateTable(
                name: "incident_tool_calls",
                schema: "incidents",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    incident_id = table.Column<Guid>(type: "uuid", nullable: false),
                    input = table.Column<string>(type: "text", nullable: false),
                    result = table.Column<string>(type: "text", nullable: false),
                    tool = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incident_tool_calls", x => x.id);
                    table.ForeignKey(
                        name: "FK_incident_tool_calls_incidents_incident_id",
                        column: x => x.incident_id,
                        principalSchema: "incidents",
                        principalTable: "incidents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_incident_tool_calls_incident_id",
                schema: "incidents",
                table: "incident_tool_calls",
                column: "incident_id");
        }
    }
}
