using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentra.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOneAlertPerSourceId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ux_alerts_tenant_id_source_alert_id",
                schema: "ingestion",
                table: "alerts",
                columns: new[] { "tenant_id", "source_alert_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_alerts_tenant_id_source_alert_id",
                schema: "ingestion",
                table: "alerts");
        }
    }
}
