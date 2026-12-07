using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentra.Projections.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreateIncidentMetrics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "projections");

            migrationBuilder.CreateTable(
                name: "incident_metrics",
                schema: "projections",
                columns: table => new
                {
                    incident_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    verdict = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    first_verdict_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    latest_verdict_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incident_metrics", x => x.incident_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_incident_metrics_tenant_id",
                schema: "projections",
                table: "incident_metrics",
                column: "tenant_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "incident_metrics",
                schema: "projections");
        }
    }
}
