using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentra.Response.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreateResponseActionsAndPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "response");

            migrationBuilder.CreateTable(
                name: "guardrail_policies",
                schema: "response",
                columns: table => new
                {
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    isolate_device = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    disable_user = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    protected_entities = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_guardrail_policies", x => x.tenant_id);
                });

            migrationBuilder.CreateTable(
                name: "response_actions",
                schema: "response",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    incident_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    target_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    target_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decision_outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decision_reason = table.Column<string>(type: "text", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_response_actions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_response_actions_tenant_id_incident_id",
                schema: "response",
                table: "response_actions",
                columns: new[] { "tenant_id", "incident_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "guardrail_policies",
                schema: "response");

            migrationBuilder.DropTable(
                name: "response_actions",
                schema: "response");
        }
    }
}
