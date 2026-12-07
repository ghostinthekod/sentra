using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentra.Analyst.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidentDetail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "decided_by",
                schema: "analyst",
                table: "incidents",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "reasons",
                schema: "analyst",
                table: "incidents",
                type: "text[]",
                nullable: false,
                // An incident listed before this step has no reasons on record.
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<string>(
                name: "trail",
                schema: "analyst",
                table: "incidents",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "triaged_at",
                schema: "analyst",
                table: "incidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "incident_alerts",
                schema: "analyst",
                columns: table => new
                {
                    alert_id = table.Column<Guid>(type: "uuid", nullable: false),
                    incident_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incident_alerts", x => new { x.incident_id, x.alert_id });
                    table.ForeignKey(
                        name: "FK_incident_alerts_incidents_incident_id",
                        column: x => x.incident_id,
                        principalSchema: "analyst",
                        principalTable: "incidents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "incident_alerts",
                schema: "analyst");

            migrationBuilder.DropColumn(
                name: "decided_by",
                schema: "analyst",
                table: "incidents");

            migrationBuilder.DropColumn(
                name: "reasons",
                schema: "analyst",
                table: "incidents");

            migrationBuilder.DropColumn(
                name: "trail",
                schema: "analyst",
                table: "incidents");

            migrationBuilder.DropColumn(
                name: "triaged_at",
                schema: "analyst",
                table: "incidents");
        }
    }
}
